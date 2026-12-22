using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Xna.Framework.Graphics;
using ClassicUO.Utility.Logging;
using ClassicUO.Game.UI;
using ClassicUO.Game.UI.Gumps;

namespace ClassicUO.Game.Managers
{
    internal class MapWebServerManager
    {
        private enum WebMapMode
        {
            Stopped,
            Hosting,
            Remote
        }

        // One long-lived client per process; HttpClient is thread-safe and reuses connections.
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };

        // Consecutive failed push attempts before a remote client presumes the host is gone.
        private const int TakeOverFailureThreshold = 3;

        private static MapWebServerManager _instance;

        private readonly MapWebServer _server;
        private readonly string _clientId = Guid.NewGuid().ToString("N");
        private readonly object _lifecycleLock = new object();

        private WebMapMode _mode = WebMapMode.Stopped;
        private int _lifecycleGeneration;
        private int _port = 8088;
        private CancellationTokenSource _remoteCts;

        public static MapWebServerManager Instance => _instance ??= new MapWebServerManager();

        private MapWebServerManager()
        {
            _server = new MapWebServer { LocalClientId = _clientId };
        }

        /// <summary>
        /// Stable identifier for this client process, used by browsers to tell the hosting
        /// client's own viewer apart from joined (remote) clients' viewers.
        /// </summary>
        public string ClientId => _clientId;

        public bool IsRunning
        {
            get
            {
                lock (_lifecycleLock) return _mode != WebMapMode.Stopped;
            }
        }

        public int Port
        {
            get
            {
                lock (_lifecycleLock) return _port;
            }
        }

        public async Task<bool> Start(int? port = null)
        {
            int generation;

            lock (_lifecycleLock)
            {
                if (_mode != WebMapMode.Stopped) return true;
                generation = _lifecycleGeneration;
            }

            int serverPort = port ?? Configuration.ProfileManager.CurrentProfile?.WebMapServerPort ?? 8088;

            // A client started earlier may already own the port. Join it so every multi-client
            // shows on the same web map instead of racing for the listener.
            if (await TryJoinExistingServer(serverPort, generation))
                return true;

            return await StartLocal(serverPort, generation);
        }

        private async Task<bool> StartLocal(int serverPort, int generation)
        {
            int mapIndex = World.Instance?.MapIndex ?? 0;
            Texture2D mapTexture = WorldMapGump.GetMapTextureForMap();

            if (mapTexture == null || mapTexture.IsDisposed)
            {
                await WorldMapGump.LoadMapTextureForMap(mapIndex);
                mapTexture = WorldMapGump.GetMapTextureForMap();

                if (mapTexture == null || mapTexture.IsDisposed)
                {
                    Log.Error("Map texture not available - please open the world map first");
                    GameActions.Print(World.Instance, "Please open the world map first", 0x21);
                    return false;
                }
            }

            if (TryStartHosting(serverPort, generation))
            {
                // Generate PNG asynchronously to avoid blocking
                _ = GenerateMapPngAsync();
                return true;
            }

            // Lost the bind to a server that came up between our probe and our attempt, or a
            // Stop cancelled this start.
            if (await TryJoinExistingServer(serverPort, generation))
                return true;

            Log.Error($"Map Web Server: failed to start on port {serverPort}");
            return false;
        }

        // Binds the listener and switches to hosting. Returns false if Stop ran during the
        // start (generation changed) or another client already owns the port.
        private bool TryStartHosting(int serverPort, int generation)
        {
            lock (_lifecycleLock)
            {
                if (generation != _lifecycleGeneration || _mode != WebMapMode.Stopped)
                    return false;

                if (!_server.Start(serverPort))
                    return false;

                _mode = WebMapMode.Hosting;
                _port = serverPort;
                return true;
            }
        }

        private async Task<bool> TryJoinExistingServer(int serverPort, int generation)
        {
            RemotePlayerUpdate update = SafeBuildRemoteUpdate();

            // Not in world yet - nothing to register, and a later Start can retry.
            if (update == null) return false;

            try
            {
                using var content = new StringContent(
                    JsonSerializer.Serialize(update, MapWebServerJsonContext.Default.RemotePlayerUpdate),
                    Encoding.UTF8,
                    "application/json"
                );

                using HttpResponseMessage response = await Http.PostAsync($"http://localhost:{serverPort}/api/register", content);

                if (!response.IsSuccessStatusCode)
                    return false;
            }
            catch (Exception ex)
            {
                Log.Info($"Map Web Server: no existing server on port {serverPort} ({ex.Message})");
                return false;
            }

            lock (_lifecycleLock)
            {
                if (generation != _lifecycleGeneration || _mode != WebMapMode.Stopped)
                    return false;

                _mode = WebMapMode.Remote;
                _port = serverPort;
                StartRemotePushLoopLocked(serverPort, generation);
            }

            // The host serves this client's map texture from the install-wide PNG cache, so
            // make sure this client's facet has been generated there.
            _ = GenerateMapPngAsync();

            Log.Info($"Map Web Server: joined existing server on http://localhost:{serverPort}");
            GameActions.Print(World.Instance, "Web map: connected to another client's server", 0x44);
            return true;
        }

        private RemotePlayerUpdate BuildRemoteUpdate()
        {
            World world = World.Instance;

            if (world == null || !world.InGame || world.Player == null)
                return null;

            return new RemotePlayerUpdate
            {
                ClientId = _clientId,
                Data = MapWebServer.BuildViewData(world)
            };
        }

        // Building a snapshot walks world collections that the main thread may be rebuilding
        // (map change, marker reload). A throw there is not a host failure, so report "nothing
        // to send" instead of letting it count against the push loop's takeover threshold.
        private RemotePlayerUpdate SafeBuildRemoteUpdate()
        {
            try
            {
                return BuildRemoteUpdate();
            }
            catch (Exception ex)
            {
                Log.Warn($"Map Web Server: failed to build player snapshot: {ex.Message}");
                return null;
            }
        }

        private void StartRemotePushLoopLocked(int serverPort, int generation)
        {
            var cts = new CancellationTokenSource();
            _remoteCts = cts;
            _ = Task.Run(() => RunRemotePushLoopAsync(serverPort, generation, cts));
        }

        private async Task RunRemotePushLoopAsync(int serverPort, int generation, CancellationTokenSource cts)
        {
            try
            {
                await RemotePushLoop(serverPort, generation, cts.Token);
            }
            finally
            {
                // Stop may cancel on another thread while the loop is ending.
                try { cts.Dispose(); } catch { }
            }
        }

        // Pushes this client's player snapshot to the hosting client once per second. After
        // repeated failures the host is presumed gone and this client takes over hosting.
        private async Task RemotePushLoop(int serverPort, int generation, CancellationToken token)
        {
            int consecutiveFailures = 0;

            while (!token.IsCancellationRequested)
            {
                bool ok;

                try
                {
                    RemotePlayerUpdate update = SafeBuildRemoteUpdate();

                    if (update == null)
                    {
                        // Out of world or the world is mid-rebuild: nothing to push, and not a
                        // host failure.
                        ok = true;
                    }
                    else
                    {
                        using var content = new StringContent(
                            JsonSerializer.Serialize(update, MapWebServerJsonContext.Default.RemotePlayerUpdate),
                            Encoding.UTF8,
                            "application/json"
                        );

                        using HttpResponseMessage response = await Http.PostAsync(
                            $"http://localhost:{serverPort}/api/register",
                            content,
                            token
                        );

                        ok = response.IsSuccessStatusCode;
                    }
                }
                catch (OperationCanceledException)
                {
                    // An HttpClient timeout also surfaces as a cancellation; only the
                    // shutdown token should end the loop. A timeout is a failed push.
                    if (token.IsCancellationRequested)
                        break;

                    ok = false;
                }
                catch
                {
                    ok = false;
                }

                consecutiveFailures = ok ? 0 : consecutiveFailures + 1;

                if (consecutiveFailures >= TakeOverFailureThreshold)
                {
                    if (TryTakeOverHosting(serverPort, generation, token))
                    {
                        Log.Info($"Map Web Server: took over hosting on http://localhost:{serverPort}");
                        GameActions.Print(World.Instance, "Web map: took over hosting", 0x44);
                        _ = GenerateMapPngAsync();
                        return;
                    }

                    consecutiveFailures = 0;
                }

                try
                {
                    await Task.Delay(1000, token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        // Promotes a remote client to host once the previous host stops responding.
        private bool TryTakeOverHosting(int serverPort, int generation, CancellationToken token)
        {
            lock (_lifecycleLock)
            {
                if (token.IsCancellationRequested) return false;
                if (_mode != WebMapMode.Remote) return false;
                if (generation != _lifecycleGeneration) return false;

                if (!_server.Start(serverPort))
                    return false;

                _mode = WebMapMode.Hosting;
                _port = serverPort;
                _remoteCts = null;
                return true;
            }
        }

        public void Stop()
        {
            CancellationTokenSource cts;

            lock (_lifecycleLock)
            {
                _lifecycleGeneration++;
                _mode = WebMapMode.Stopped;
                _server?.Stop();

                cts = _remoteCts;
                _remoteCts = null;
            }

            // Cancel outside the lock: a cancellation callback could otherwise re-enter us.
            if (cts != null)
            {
                try { cts.Cancel(); } catch { }
            }
        }

        private async Task GenerateMapPngAsync()
        {
            try
            {
                int mapIndex = World.Instance?.MapIndex ?? 0;

                Log.Info($"Generating PNG for map {mapIndex}...");

                // Ensure the map PNG file is generated on disk
                await WorldMapGump.LoadMapTextureForMap(mapIndex);
                string pngFilePath = WorldMapGump.GetMapPngPath();

                // Retry if the PNG file isn't ready yet (may happen during map change)
                int retries = 0;
                while (string.IsNullOrEmpty(pngFilePath) || !File.Exists(pngFilePath))
                {
                    if (retries >= 100)
                    {
                        Log.Warn($"Map PNG not available for map {mapIndex}. Open the world map gump to generate it.");
                        GameActions.Print(World.Instance, "Please open world map gump first", 0x21);
                        return;
                    }
                    Log.Warn($"Map PNG not ready yet, retrying in 1000ms... (attempt {retries + 1})");
                    await Task.Delay(1000);
                    await WorldMapGump.LoadMapTextureForMap(mapIndex);
                    pngFilePath = WorldMapGump.GetMapPngPath();
                    retries++;
                }

                Log.Info($"Reading map PNG for map {mapIndex} from {pngFilePath}...");
                var startTime = System.Diagnostics.Stopwatch.StartNew();

                // Read the already-generated PNG file directly — no GPU operations needed
                byte[] pngData = await Task.Run(() => File.ReadAllBytes(pngFilePath));

                _server?.SetCachedMapPng(pngData, mapIndex);

                startTime.Stop();
                Log.Info($"PNG read took {startTime.ElapsedMilliseconds}ms, size: {pngData.Length / 1024}KB");

                bool hosting;
                lock (_lifecycleLock) hosting = _mode == WebMapMode.Hosting;

                if (hosting)
                    GameActions.Print(World.Instance, "Map loaded in browser", 0x44);
            }
            catch (Exception ex)
            {
                Log.Error($"Failed to generate map PNG: {ex.Message}");
                GameActions.Print(World.Instance, "Failed to load map texture", 0x21);
            }
        }

        public void RegenerateMapPng()
        {
            // Every client regenerates its own facet's PNG: the host serves textures from the
            // shared PNG cache, so a joined client's map change must land there too.
            bool running;
            lock (_lifecycleLock) running = _mode != WebMapMode.Stopped;

            if (!running)
                return;

            // Clear old cached PNG first
            _server?.ClearCache();
            Log.Info("Map changed - regenerating PNG for web map");

            // Check if there's a WorldMapGump open - if so, it will handle loading the new map texture
            WorldMapGump worldMapGump = UIManager.GetGump<WorldMapGump>();
            if (worldMapGump != null)
            {
                Log.Info("WorldMapGump is open - waiting for it to load the new map before regenerating PNG");
                // Wait a bit for the WorldMapGump to finish loading the new map
                _ = Task.Delay(2000).ContinueWith(_ => GenerateMapPngAsync());
            }
            else
            {
                _ = GenerateMapPngAsync();
            }
        }

        public void Dispose()
        {
            Stop();
            _server?.Dispose();
        }
    }
}
