// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml;
using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Managers.EnhancedMap;
using ClassicUO.Game.Managers.Hotkeys;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.MyraWindows;
using ClassicUO.Game.UI.MyraWindows.Widgets;
using ClassicUO.Input;
using ClassicUO.IO;
using ClassicUO.Renderer;
using ClassicUO.Utility;
using ClassicUO.Utility.Logging;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SDL3;
using System.Text.Json.Serialization;
using static ClassicUO.Game.UI.Gumps.WorldMapGump;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Formats.Png;
using ClassicUO.Network.Encryption;
using System.Text;
using System.Runtime.InteropServices;
using System.Threading;
using ClassicUO.Assets;

namespace ClassicUO.Game.UI.Gumps;

public enum WorldMapDoubleClickAction
{
    ToggleLock,
    ToggleFullscreen
}

[JsonSourceGenerationOptions(WriteIndented = true, GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(ZonesFile), GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(ZonesFileZoneData), GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(List<ZonesFileZoneData>), GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(List<int>), GenerationMode = JsonSourceGenerationMode.Metadata)]
sealed partial class ZonesJsonContext : JsonSerializerContext { }

public class WorldMapGump : ResizableGump
{
    public const string USER_MARKERS_FILE = "userMarkers";

    /// <summary>UO text hue that renders as green.</summary>
    private const int EnhancedMapStatusHue = 0x0044;

    private static readonly string[] _mapFilesPath = [Path.Combine(CUOEnviroment.ExecutablePath, "Data", "Client"), Path.Combine(Settings.GlobalSettings.ResolvedUltimaOnlineDirectory, "MapMarkers"), Path.Combine(CUOEnviroment.ExecutablePath, "Data", FileSystemHelper.RemoveInvalidChars(World.Instance.ServerName), "MapMarkers")];
    private static readonly string[] _mapIconsPath = [Path.Combine(CUOEnviroment.ExecutablePath, "Data", "Client", "MapIcons"), Path.Combine(Settings.GlobalSettings.ResolvedUltimaOnlineDirectory, "MapIcons"), Path.Combine(CUOEnviroment.ExecutablePath, "Data", FileSystemHelper.RemoveInvalidChars(World.Instance.ServerName), "MapIcons")];

    private static readonly string _mapsCachePath = Path.Combine(CUOEnviroment.ExecutablePath, "Data", "Client", "MapsCache");
    private static readonly string UserMarkersFilePath = Path.Combine(CUOEnviroment.ExecutablePath, "Data", "Client", $"{USER_MARKERS_FILE}.usr");
    public static readonly List<WMapMarkerFile> _markerFiles = new List<WMapMarkerFile>();
    public static readonly Dictionary<string, Texture2D> _markerIcons = new Dictionary<string, Texture2D>();
    // Maps a marker icon name (file name without extension, lowercased) to the full path of the
    // source icon file on disk. Used by the web map so it can serve the original icon file by its
    // path instead of streaming rendered GPU textures.
    public static readonly Dictionary<string, string> _markerIconPaths = new Dictionary<string, string>();
    private static readonly float[] _zooms = new float[11] { 0.125f, 0.25f, 0.5f, 0.75f, 1f, 1.5f, 2f, 4f, 6f, 8f, 10f };
    private static readonly Color _semiTransparentWhiteForGrid = new Color(255, 255, 255, 56);
    private const float PanicFlashMaxAlpha = 110f / 255f;
    private static Point _last_position = new Point(100, 100);
    private static Texture2D _mapTexture;
    private static string _mapPngFilePath;
    private Map.Map _map = null;

    private Point _center, _lastScroll, _scroll;
    private Point? _lastMousePosition = null;

    /// <summary>World coordinate last right-clicked on the map; the target for EnhancedMap alerts.</summary>
    private Point _lastAlertWorld;
    private bool _flipMap = true;
    private bool _freeView;
    private List<string> _hiddenMarkerFiles;
    private bool _isScrolling;
    private bool _mapMarkersLoaded;
    private List<string> _hiddenZoneFiles;
    private ZoneSets _zoneSets = new ZoneSets();

    private static Mobile following;

    public Texture2D MapTexture => _mapTexture;

    private Renderer.SpriteFont _markerFont = Fonts.Map1;
    private int _markerFontIndex = 1;

    // When a TTF font is selected all names/markers are rendered through cached TextBox
    // instances instead of the sprite-font DrawString methods. An empty name means the
    // sprite-font styles (_markerFont) are used instead.
    private string _ttfFont = string.Empty;
    private int _ttfFontSize = 20;
    private const int TTF_FONT_SIZE_MIN = 6;
    private const int TTF_FONT_SIZE_MAX = 60;
    // TextBoxes are cached by their text and reused across frames. Entries that have not been
    // drawn for a while are disposed in Update; everything is disposed when the gump closes.
    private readonly Dictionary<string, TextBox> _ttfTextBoxes = new Dictionary<string, TextBox>();
    private readonly Dictionary<string, long> _ttfTextBoxLastUse = new Dictionary<string, long>();
    private const long TTF_TEXTBOX_TTL = 10000;
    private bool UseTtfFont => !string.IsNullOrEmpty(_ttfFont);
    private readonly Dictionary<string, ContextMenuItemEntry> _options = new Dictionary<string, ContextMenuItemEntry>();
    private bool _showCoordinates;
    private bool _showSextantCoordinates;
    private bool _showMouseCoordinates;
    private bool _showGroupBar = true;
    private bool _showGroupName = true;
    private bool _showMarkerIcons = true;
    private bool _showMarkerNames = true;
    private bool _showMarkers = true;
    private bool _alwaysShowMarkers;
    private bool _showCorpse = true;
    private bool _showMobiles = true;
    private bool _onlySameMapPlayers = false;
    private bool _hideOffscreenNames = false;
    private bool _showMultis = true;
    private bool _showPartyMembers = true;
    private bool _showPlayerBar = true;
    private bool _showPlayerName = true;
    private bool _showResurrectionWaypoints = true;
    private int _zoomIndex = 4;
    private bool _showGridIfZoomed = true;
    private bool _allowPositionalTarget = false;
    private WorldMapDoubleClickAction _doubleClickAction = WorldMapDoubleClickAction.ToggleLock;
    private bool _isFullscreen;
    private Rectangle _preFullscreenBounds;

    private GumpPic _northIcon;

    private WMapMarker _gotoMarker;

    private Point? _navDest;
    private long _navDestSetTime;
    private List<Point> _navPath;
    private Action<int, int> _navStepFailedHandler;

    // End of the currently planned route (world coords + Z). Shift+Ctrl right-click extends
    // the path by searching from here to the new point, so multi-segment routes chain
    // A->B->C. _navSegments tracks how many segments make up the active route.
    private Point _navPlannedEnd;
    private sbyte _navPlannedEndZ;
    private int _navSegments;

    private const int MAX_NAV_REPLANS = 3;
    private int _navReplansLeft;

    // User-configurable replan budget; falls back to the default when no profile is loaded.
    private static int MaxNavReplans => ProfileManager.CurrentProfile?.WorldMapPathfindingMaxRetries >= 0
        ? ProfileManager.CurrentProfile.WorldMapPathfindingMaxRetries
        : MAX_NAV_REPLANS;

    private static int _mapLoading;
    private Task _loadingTask;
    private World _world;

    public WorldMapGump(World world) : base
    (
        world,
        400,
        400,
        100,
        100,
        0,
        0
    )
    {
        _world = world;
        CanMove = true;
        AcceptMouseInput = true;
        CanCloseWithRightClick = false;

        if (ProfileManager.CurrentProfile != null)
        {
            _last_position = ProfileManager.CurrentProfile.WorldMapPosition;
            SetLockStatus(ProfileManager.CurrentProfile.WorldMapLocked);
        }

        X = _last_position.X;
        Y = _last_position.Y;

        _map = World.Map;
        LoadSettings();

        GameActions.Print(World, TazLang.Get("world_map_loading"), 0x35);
        ChangeMap(World.MapIndex);
        OnResize();

        LoadMarkers();
        LoadZones();

        BuildGump();
    }

    public override GumpType GumpType => GumpType.WorldMap;
    public float Zoom => _zooms[_zoomIndex];

    public bool FreeView
    {
        get => _freeView;
        set
        {
            if (_freeView != value)
            {
                _freeView = value;
                SaveSettings();

                // The context menu is only rebuilt on certain events (not on every
                // right-click), so a programmatic FreeView change - e.g. via GoToMarker
                // from the web map - would leave the cached "Free view" toggle showing a
                // stale state. Keep the existing option entry in sync so the menu reflects
                // reality the next time it is shown.
                if (_options.TryGetValue("free_view", out ContextMenuItemEntry freeViewOption) && freeViewOption != null)
                {
                    freeViewOption.IsSelected = _freeView;
                }

                if (!_freeView)
                {
                    _isScrolling = false;
                    if (!IsLocked)
                    {
                        CanMove = true;
                    }
                }
            }
        }
    }

    public override void Restore(XmlElement xml)
    {
        base.Restore(xml);

        BuildGump();
    }

    private void LoadSettings()
    {
        Width = ProfileManager.CurrentProfile.WorldMapWidth;
        Height = ProfileManager.CurrentProfile.WorldMapHeight;

        SetFont(ProfileManager.CurrentProfile.WorldMapFont);

        _ttfFont = ProfileManager.CurrentProfile.WorldMapTtfFont ?? string.Empty;
        _ttfFontSize = Math.Clamp(ProfileManager.CurrentProfile.WorldMapTtfFontSize, TTF_FONT_SIZE_MIN, TTF_FONT_SIZE_MAX);

        ResizeWindow(new Point(Width, Height));

        _flipMap = ProfileManager.CurrentProfile.WorldMapFlipMap;
        _showPartyMembers = ProfileManager.CurrentProfile.WorldMapShowParty;

        World.WMapManager.SetEnable(_showPartyMembers);

        _zoomIndex = ProfileManager.CurrentProfile.WorldMapZoomIndex;

        _showCoordinates = ProfileManager.CurrentProfile.WorldMapShowCoordinates;
        _showSextantCoordinates = ProfileManager.CurrentProfile.WorldMapShowSextantCoordinates;
        _showMouseCoordinates = ProfileManager.CurrentProfile.WorldMapShowMouseCoordinates;
        _showMobiles = ProfileManager.CurrentProfile.WorldMapShowMobiles;
        _onlySameMapPlayers = ProfileManager.CurrentProfile.WorldMapOnlySameMapPlayers;
        _hideOffscreenNames = ProfileManager.CurrentProfile.WorldMapHideOffscreenNames;
        _showCorpse = ProfileManager.CurrentProfile.WorldMapShowCorpse;
        _showResurrectionWaypoints = ProfileManager.CurrentProfile.WorldMapShowResurrectionWaypoints;


        _showPlayerName = ProfileManager.CurrentProfile.WorldMapShowPlayerName;
        _showPlayerBar = ProfileManager.CurrentProfile.WorldMapShowPlayerBar;
        _showGroupName = ProfileManager.CurrentProfile.WorldMapShowGroupName;
        _showGroupBar = ProfileManager.CurrentProfile.WorldMapShowGroupBar;
        _showMarkers = ProfileManager.CurrentProfile.WorldMapShowMarkers;
        _showMultis = ProfileManager.CurrentProfile.WorldMapShowMultis;
        _showMarkerNames = ProfileManager.CurrentProfile.WorldMapShowMarkersNames;
        _alwaysShowMarkers = ProfileManager.GlobalSettings?.AlwaysShowWorldMapMarkers ?? false;


        _hiddenMarkerFiles = string.IsNullOrEmpty(ProfileManager.CurrentProfile.WorldMapHiddenMarkerFiles) ? new List<string>() : ProfileManager.CurrentProfile.WorldMapHiddenMarkerFiles.Split(',').ToList();
        _hiddenZoneFiles = string.IsNullOrEmpty(ProfileManager.CurrentProfile.WorldMapHiddenZoneFiles) ? new List<string>() : ProfileManager.CurrentProfile.WorldMapHiddenZoneFiles.Split(',').ToList();

        _showGridIfZoomed = ProfileManager.CurrentProfile.WorldMapShowGridIfZoomed;
        _allowPositionalTarget = ProfileManager.CurrentProfile.WorldMapAllowPositionalTarget;
        _doubleClickAction = ProfileManager.CurrentProfile.WorldMapDoubleClickAction;
        FreeView = ProfileManager.CurrentProfile.WorldMapFreeView;
    }

    public void SaveSettings()
    {
        if (ProfileManager.CurrentProfile == null)
        {
            return;
        }


        // While in fullscreen mode, persist the windowed (pre-fullscreen) bounds so the
        // map restores to its previous size/position rather than staying fullscreen.
        ProfileManager.CurrentProfile.WorldMapWidth = _isFullscreen ? _preFullscreenBounds.Width : Width;
        ProfileManager.CurrentProfile.WorldMapHeight = _isFullscreen ? _preFullscreenBounds.Height : Height;

        ProfileManager.CurrentProfile.WorldMapFlipMap = _flipMap;
        ProfileManager.CurrentProfile.WorldMapFreeView = FreeView;
        ProfileManager.CurrentProfile.WorldMapShowParty = _showPartyMembers;

        ProfileManager.CurrentProfile.WorldMapZoomIndex = _zoomIndex;

        ProfileManager.CurrentProfile.WorldMapShowCoordinates = _showCoordinates;
        ProfileManager.CurrentProfile.WorldMapShowSextantCoordinates = _showSextantCoordinates;
        ProfileManager.CurrentProfile.WorldMapShowMouseCoordinates = _showMouseCoordinates;
        ProfileManager.CurrentProfile.WorldMapShowMobiles = _showMobiles;
        ProfileManager.CurrentProfile.WorldMapOnlySameMapPlayers = _onlySameMapPlayers;
        ProfileManager.CurrentProfile.WorldMapHideOffscreenNames = _hideOffscreenNames;
        ProfileManager.CurrentProfile.WorldMapShowCorpse = _showCorpse;
        ProfileManager.CurrentProfile.WorldMapShowResurrectionWaypoints = _showResurrectionWaypoints;

        ProfileManager.CurrentProfile.WorldMapShowPlayerName = _showPlayerName;
        ProfileManager.CurrentProfile.WorldMapShowPlayerBar = _showPlayerBar;
        ProfileManager.CurrentProfile.WorldMapShowGroupName = _showGroupName;
        ProfileManager.CurrentProfile.WorldMapShowGroupBar = _showGroupBar;
        ProfileManager.CurrentProfile.WorldMapShowMarkers = _showMarkers;
        ProfileManager.CurrentProfile.WorldMapShowMultis = _showMultis;
        ProfileManager.CurrentProfile.WorldMapShowMarkersNames = _showMarkerNames;
        if (ProfileManager.GlobalSettings != null)
        {
            ProfileManager.GlobalSettings.AlwaysShowWorldMapMarkers = _alwaysShowMarkers;
        }

        ProfileManager.CurrentProfile.WorldMapHiddenMarkerFiles = string.Join(",", _hiddenMarkerFiles);
        ProfileManager.CurrentProfile.WorldMapHiddenZoneFiles = string.Join(",", _hiddenZoneFiles);

        ProfileManager.CurrentProfile.WorldMapFont = _markerFontIndex;
        ProfileManager.CurrentProfile.WorldMapTtfFont = _ttfFont;
        ProfileManager.CurrentProfile.WorldMapTtfFontSize = _ttfFontSize;

        ProfileManager.CurrentProfile.WorldMapShowGridIfZoomed = _showGridIfZoomed;
        ProfileManager.CurrentProfile.WorldMapPosition = _isFullscreen ? new Point(_preFullscreenBounds.X, _preFullscreenBounds.Y) : new Point(X, Y);
        ProfileManager.CurrentProfile.WorldMapAllowPositionalTarget = _allowPositionalTarget;
        ProfileManager.CurrentProfile.WorldMapDoubleClickAction = _doubleClickAction;
    }

    private bool ParseBool(string boolStr) => bool.TryParse(boolStr, out bool value) && value;

    private void BuildGump()
    {
        BuildContextMenu();
        _northIcon?.Dispose();
        _northIcon = new GumpPic(0, 0, 5021, 0) { Width = 22, Height = 25 };
        _northIcon.X = Width - _northIcon.Width - BorderControl.BorderSize;
        _northIcon.Y = !_flipMap ? Height - _northIcon.Height - BorderControl.BorderSize : BorderControl.BorderSize;
        Add(_northIcon);
    }

    public override void OnResize()
    {
        base.OnResize();
        if (_northIcon != null)
        {
            _northIcon.X = Width - _northIcon.Width - BorderControl.BorderSize;
            _northIcon.Y = !_flipMap ? Height - _northIcon.Height - BorderControl.BorderSize : BorderControl.BorderSize;
        }
    }

    private void BuildOptionDictionary()
    {
        _options.Clear();

        _options["show_all_markers"] = new ContextMenuItemEntry(TazLang.Get("show_all_markers"), () => { _showMarkers = !_showMarkers; SaveSettings(); }, true, _showMarkers);
        _options["always_show_markers"] = new ContextMenuItemEntry(TazLang.Get("always_show_markers"), () => { _alwaysShowMarkers = !_alwaysShowMarkers; SaveSettings(); }, true, _alwaysShowMarkers);
        _options["show_marker_names"] = new ContextMenuItemEntry(TazLang.Get("show_marker_names"), () => { _showMarkerNames = !_showMarkerNames; SaveSettings(); }, true, _showMarkerNames);
        _options["show_marker_icons"] = new ContextMenuItemEntry(TazLang.Get("show_marker_icons"), () => { _showMarkerIcons = !_showMarkerIcons; SaveSettings(); }, true, _showMarkerIcons);
        _options["flip_map"] = new ContextMenuItemEntry(TazLang.Get("flip_map"), () =>
        {
            _flipMap = !_flipMap; SaveSettings();
            if (_northIcon != null)
            {
                _northIcon.X = Width - _northIcon.Width - BorderControl.BorderSize;
                _northIcon.Y = !_flipMap ? Height - _northIcon.Height - BorderControl.BorderSize : BorderControl.BorderSize;
            }
        }, true, _flipMap);

        _options["goto_location"] = new ContextMenuItemEntry
        (
            TazLang.Get("map_goto_location", "Go to location"),
            () => LocationGoWindow.Show(
                    World,
                    (x, y) => GoToMarker(x, y, true),
                    ClearGoToMarker,
                    _gotoMarker != null // Pass in the current marker location, if any
                        ? new Point(_gotoMarker.X, _gotoMarker.Y)
                        : null
                )
        );

        _options["pathfind_location"] = new ContextMenuItemEntry
        (
            TazLang.Get("map_pathfind_location", "Pathfind to location"),
            () => LocationGoWindow.Show(
                    World,
                    (x, y) => BeginFreshNavTo(_world.Map.Index, x, y),
                    null
                )
        );

        _options["free_view"] = new ContextMenuItemEntry(TazLang.Get("free_view"), () => { FreeView = !FreeView; }, true, FreeView);

        for (int i = 0; i < MapLoader.MAPS_COUNT; i++)
        {
            int idx = i;

            _options[$"free_view_map_{idx}"] = new ContextMenuItemEntry
            (
                string.Format(TazLang.Get("world_map_change_map0"), idx), () =>
                {
                    FreeView = true;
                    ChangeMap(idx);
                }
            );
        }

        _options["show_party_members"] = new ContextMenuItemEntry
        (
            TazLang.Get("show_party_members"),
            () =>
            {
                _showPartyMembers = !_showPartyMembers;

                World.WMapManager.SetEnable(_showPartyMembers);
                SaveSettings();
            },
            true,
            _showPartyMembers
        );
        _options["show_corpse"] = new ContextMenuItemEntry("Show my Corpse", () => { _showCorpse = !_showCorpse; SaveSettings(); }, true, _showCorpse);

        _options["show_mobiles"] = new ContextMenuItemEntry(TazLang.Get("show_mobiles"), () => { _showMobiles = !_showMobiles; SaveSettings(); }, true, _showMobiles);

        _options["only_same_map_players"] = new ContextMenuItemEntry(TazLang.Get("only_same_map_players"), () => { _onlySameMapPlayers = !_onlySameMapPlayers; SaveSettings(); }, true, _onlySameMapPlayers);

        _options["show_multis"] = new ContextMenuItemEntry(TazLang.Get("show_houses_boats"), () => { _showMultis = !_showMultis; SaveSettings(); }, true, _showMultis);

        _options["show_your_name"] = new ContextMenuItemEntry(TazLang.Get("show_your_name"), () => { _showPlayerName = !_showPlayerName; SaveSettings(); }, true, _showPlayerName);

        _options["show_your_healthbar"] = new ContextMenuItemEntry(TazLang.Get("show_your_healthbar"), () => { _showPlayerBar = !_showPlayerBar; SaveSettings(); }, true, _showPlayerBar);

        _options["show_party_name"] = new ContextMenuItemEntry(TazLang.Get("show_group_name"), () => { _showGroupName = !_showGroupName; SaveSettings(); }, true, _showGroupName);

        _options["show_party_healthbar"] = new ContextMenuItemEntry(TazLang.Get("show_group_healthbar"), () => { _showGroupBar = !_showGroupBar; SaveSettings(); }, true, _showGroupBar);

        _options["hide_offscreen_names"] = new ContextMenuItemEntry(TazLang.Get("world_map_hide_offscreen_names"), () => { _hideOffscreenNames = !_hideOffscreenNames; SaveSettings(); }, true, _hideOffscreenNames);

        _options["show_coordinates"] = new ContextMenuItemEntry(TazLang.Get("show_your_coordinates"), () => { _showCoordinates = !_showCoordinates; SaveSettings(); }, true, _showCoordinates);

        _options["show_resurrection_waypoints"] = new ContextMenuItemEntry(TazLang.Get("show_resurrection_waypoints"), () => { _showResurrectionWaypoints = !_showResurrectionWaypoints; SaveSettings(); }, true, _showResurrectionWaypoints);

        _options["show_sextant_coordinates"] = new ContextMenuItemEntry(TazLang.Get("show_sextant_coordinates"), () => { _showSextantCoordinates = !_showSextantCoordinates; }, true, _showSextantCoordinates);

        _options["sextant_base_coordinates"] = new ContextMenuItemEntry(TazLang.Get("map_sextant_base_location", "Set sextant base coordinates"), OpenSextantBaseOptions);

        _options["show_mouse_coordinates"] = new ContextMenuItemEntry(TazLang.Get("show_mouse_coordinates"), () => { _showMouseCoordinates = !_showMouseCoordinates; }, true, _showMouseCoordinates);

        _options["allow_positional_target"] = new ContextMenuItemEntry(
            TazLang.Get("allow_positional_targeting"), () => { _allowPositionalTarget = !_allowPositionalTarget; SaveSettings(); }, true, _allowPositionalTarget
        );

        _options["markers_manager"] = new ContextMenuItemEntry(TazLang.Get("markers_manager"),
            () => MarkersManagerWindow.Show(World)
        );

        _options["add_marker_on_player"] = new ContextMenuItemEntry(TazLang.Get("add_marker_on_player"), () => AddMarkerOnPlayer());

        _options["open_web_map"] = new ContextMenuItemEntry("Open Web Map (Browser)", GameActions.OpenWorldMapWebWindow);

        _options["enhanced_map"] = new ContextMenuItemEntry(TazLang.Get("enhancedmap_open_settings", "EnhancedMap settings"), EnhancedMapManager.OpenSettingsWindow);

        _options["enhanced_map_chat"] = new ContextMenuItemEntry(TazLang.Get("enhancedmap_chat_open", "EnhancedMap chat"), EnhancedMapChatWindow.Show);

        if (EnhancedMapManager.Instance.CanSendAlert)
        {
            var sendAlert = new ContextMenuItemEntry(TazLang.Get("enhancedmap_send_alert", "Send Alert"));
            sendAlert.Add(new ContextMenuItemEntry(TazLang.Get("enhancedmap_send_alert_custom", "New alert..."), () => PromptEnhancedMapAlert()));
            sendAlert.Add(new ContextMenuItemEntry(""));

            sendAlert.Add(new ContextMenuItemEntry(TazLang.Get("enhancedmap_alert_warning", "Warning"), () => SendEnhancedMapAlert(TazLang.Get("enhancedmap_alert_warning", "Warning"))));
            sendAlert.Add(new ContextMenuItemEntry(TazLang.Get("enhancedmap_alert_danger", "Danger"), () => SendEnhancedMapAlert(TazLang.Get("enhancedmap_alert_danger", "Danger"))));
            sendAlert.Add(new ContextMenuItemEntry(TazLang.Get("enhancedmap_alert_treasure", "Treasure"), () => SendEnhancedMapAlert(TazLang.Get("enhancedmap_alert_treasure", "Treasure"))));
            sendAlert.Add(new ContextMenuItemEntry(TazLang.Get("enhancedmap_alert_meet_here", "Meet here"), () => SendEnhancedMapAlert(TazLang.Get("enhancedmap_alert_meet_here", "Meet here"))));

            string lastAlert = EnhancedMapManager.Instance.LastAlertName;

            if (!string.IsNullOrEmpty(lastAlert))
            {
                sendAlert.Add(new ContextMenuItemEntry(""));
                sendAlert.Add(new ContextMenuItemEntry(lastAlert, () => SendEnhancedMapAlert(lastAlert)));
            }

            _options["send_alert"] = sendAlert;
        }

        _options["auto_start_web_map"] = new ContextMenuItemEntry("Auto start web map", () =>
        {
            ProfileManager.CurrentProfile.WebMapAutoStart = !ProfileManager.CurrentProfile.WebMapAutoStart;
            if (!MapWebServerManager.Instance.IsRunning)
                _ = MapWebServerManager.Instance.Start();

        }, true, ProfileManager.CurrentProfile.WebMapAutoStart);

        _options["saveclose"] = new ContextMenuItemEntry(TazLang.Get("save_close"), Dispose);

        _options["show_grid_if_zoomed"] = new ContextMenuItemEntry(TazLang.Get("grid_if_zoomed"), () => { _showGridIfZoomed = !_showGridIfZoomed; SaveSettings(); }, true, _showGridIfZoomed);

        _options["reset_map_cache"] = new ContextMenuItemEntry(TazLang.Get("reset_maps_cache"), () =>
        {
            if(Directory.Exists(_mapsCachePath))
                Directory.GetFiles(_mapsCachePath, "*.png").ForEach(s => File.Delete(s));
        }, false);
    }

    /// <summary>
    /// Opens a quick options window for editing the base X,Y map coordinates (Lord British's throne,
    /// i.e. 0° 0'N 0° 0'E) used to anchor sextant coordinate conversions. Values are persisted to the
    /// current profile so every conversion (map display, go-to, web map) shares the same origin.
    /// </summary>
    private void OpenSextantBaseOptions()
    {
        string title = TazLang.Get("map_sextant_base_title", "Sextant Base Coordinates");

        var existing = QuickOptionsWindow.GetExisting(title);
        if (existing != null)
        {
            existing.CenterInScreen();
            existing.BringOnTop();
            return;
        }

        Profile profile = ProfileManager.CurrentProfile;
        if (profile == null)
            return;

        var w = new QuickOptionsWindow(title);

        w.AddLabel(TazLang.Get("map_sextant_base_desc", "Base map X,Y used to convert sextant coordinates (0° 0'N 0° 0'E)."));

        w.AddInput(TazLang.Get("map_sextant_base_x", "Base X:"), profile.WorldMapSextantBaseX.ToString(), v =>
        {
            if (int.TryParse(v, out int x))
                profile.WorldMapSextantBaseX = x;
        }, 100, inputFilter: MyraInputBox.DigitInputFilter);

        w.AddInput(TazLang.Get("map_sextant_base_y", "Base Y:"), profile.WorldMapSextantBaseY.ToString(), v =>
        {
            if (int.TryParse(v, out int y))
                profile.WorldMapSextantBaseY = y;
        }, 100, inputFilter: MyraInputBox.DigitInputFilter);
    }

    /// <summary>
    /// Prompts for the label to attach to a new EnhancedMap alert, then sends it at the last map
    /// location the user right-clicked. The label is a local echo only: the server stamps the
    /// sender's account name onto the alert it rebroadcasts to the room.
    /// </summary>
    private void PromptEnhancedMapAlert()
    {
        string title = TazLang.Get("enhancedmap_send_alert_title", "Send Alert");

        var existing = QuickOptionsWindow.GetExisting(title);
        if (existing != null)
        {
            existing.CenterInScreen();
            existing.BringOnTop();
            return;
        }

        EnhancedMapManager manager = EnhancedMapManager.Instance;
        string text = string.IsNullOrEmpty(manager.LastAlertName) ? World.Player?.Name ?? string.Empty : manager.LastAlertName;

        var window = new QuickOptionsWindow(title);
        window.AddInput(TazLang.Get("enhancedmap_send_alert_message", "Message"), text, value => text = value);
        window.AddButton(TazLang.Get("enhancedmap_send_alert_send", "Send"), () =>
        {
            SendEnhancedMapAlert(text);
            window.Dispose();
        });
    }

    /// <summary>Sends an EnhancedMap alert at the last right-clicked map location and echoes it locally.</summary>
    private void SendEnhancedMapAlert(string name)
    {
        EnhancedMapManager manager = EnhancedMapManager.Instance;

        name = name?.Trim() ?? string.Empty;

        if (string.IsNullOrEmpty(name))
            name = World.Player?.Name ?? string.Empty;

        manager.SendAlert(_lastAlertWorld.X, _lastAlertWorld.Y);
        manager.AddLocalAlert(_lastAlertWorld.X, _lastAlertWorld.Y, name);
        manager.LastAlertName = name;
    }

    public void GoToMarker(int x, int y, bool isManualType)
    {
        FreeView = true;

        _gotoMarker = new WMapMarker
        {
            Color = Color.Aquamarine,
            MapId = _map.Index,
            Name = isManualType ? $"Go to: {x}, {y}" : "",
            X = x,
            Y = y,
            ZoomIndex = 1
        };

        _center.X = x;
        _center.Y = y;
    }

    /// <summary>
    /// Clears the current <em>Go-To</em> marker, if it was set
    /// </summary>
    public void ClearGoToMarker() => _gotoMarker = null;

    private void BuildContextMenuForZones(ContextMenuControl parent)
    {
        var zoneOptions = new ContextMenuItemEntry(TazLang.Get("map_zone_options"));

        zoneOptions.Add(_options["show_grid_if_zoomed"]);
        zoneOptions.Add(new ContextMenuItemEntry(TazLang.Get("map_zone_reload"), () => { LoadZones(); BuildContextMenu(); }));
        zoneOptions.Add(new ContextMenuItemEntry(""));

        if (_zoneSets.ZoneSetDict.Count < 1)
        {
            zoneOptions.Add(new ContextMenuItemEntry(TazLang.Get("map_zone_none")));
        }
        else
        {
            foreach (KeyValuePair<string, ZoneSet> entry in _zoneSets.ZoneSetDict)
            {
                string filename = entry.Key;
                ZoneSet zoneSet = entry.Value;

                zoneOptions.Add
                (
                    new ContextMenuItemEntry
                    (
                        String.Format(TazLang.Get("map_zone_file_name"), zoneSet.NiceFileName),
                        () =>
                        {
                            zoneSet.Hidden = !zoneSet.Hidden;

                            if (!zoneSet.Hidden)
                            {
                                string hiddenFile = _hiddenZoneFiles.FirstOrDefault(x => x.Equals(filename));

                                if (!string.IsNullOrEmpty(hiddenFile))
                                {
                                    _hiddenZoneFiles.Remove(hiddenFile);
                                }
                            }
                            else
                            {
                                _hiddenZoneFiles.Add(filename);
                            }
                        },
                        true,
                        !entry.Value.Hidden
                    )
                );
            }
        }

        parent.Add(zoneOptions);
    }

    public override void CloseWithRightClick()
    {
        if (!Keyboard.Ctrl)
        {
            BuildContextMenu();
            ContextMenu?.Show();
        }
        return;
    }

    public static void FollowMobile(Mobile m) => following = m;

    private void BuildContextMenu()
    {
        BuildOptionDictionary();

        ContextMenu?.Dispose();
        ContextMenu = new ContextMenuControl(this);

        var follow = new ContextMenuItemEntry(TazLang.Get("map_follow"));
        follow.Add(new ContextMenuItemEntry(TazLang.Get("map_yourself"), () => { following = World.Player; }, true));
        if (World.Party != null && World.Party.Leader != 0)
        {
            foreach (PartyMember e in World.Party.Members)
            {
                if (e != null && SerialHelper.IsValid(e.Serial))
                {
                    Mobile mob = World.Mobiles.Get(e.Serial);
                    if (mob != null && mob.Serial != World.Player.Serial)
                    {
                        follow.Add(new ContextMenuItemEntry(e.Name, () => { following = mob; }, true));
                    }
                }
            }
        }
        ContextMenu.Add(follow);

        // Font style choice applies to both marker names and mobile/entity names, so it
        // lives on the main context menu (not the marker submenu). Selecting a sprite-font
        // style also turns off any active TTF font.
        var markerFontEntry = new ContextMenuItemEntry(TazLang.Get("font_style"));
        markerFontEntry.Add(new ContextMenuItemEntry(string.Format(TazLang.Get("style0"), 1), () => { SetFont(1); SaveSettings(); }, true, !UseTtfFont && _markerFontIndex == 1));
        markerFontEntry.Add(new ContextMenuItemEntry(string.Format(TazLang.Get("style0"), 2), () => { SetFont(2); SaveSettings(); }, true, !UseTtfFont && _markerFontIndex == 2));
        markerFontEntry.Add(new ContextMenuItemEntry(string.Format(TazLang.Get("style0"), 3), () => { SetFont(3); SaveSettings(); }, true, !UseTtfFont && _markerFontIndex == 3));
        markerFontEntry.Add(new ContextMenuItemEntry(string.Format(TazLang.Get("style0"), 4), () => { SetFont(4); SaveSettings(); }, true, !UseTtfFont && _markerFontIndex == 4));
        markerFontEntry.Add(new ContextMenuItemEntry(string.Format(TazLang.Get("style0"), 5), () => { SetFont(5); SaveSettings(); }, true, !UseTtfFont && _markerFontIndex == 5));
        markerFontEntry.Add(new ContextMenuItemEntry(string.Format(TazLang.Get("style0"), 6), () => { SetFont(6); SaveSettings(); }, true, !UseTtfFont && _markerFontIndex == 6));
        ContextMenu.Add(markerFontEntry);

        ContextMenu.Add(BuildTtfFontMenu());

        var markersEntry = new ContextMenuItemEntry(TazLang.Get("map_marker_options"));
        markersEntry.Add(new ContextMenuItemEntry(TazLang.Get("reload_markers"), LoadMarkers));
        markersEntry.Add(new ContextMenuItemEntry(TazLang.Get("map_import_map_file", "Import Map File"), ImportMapFile));

        markersEntry.Add(_options["show_all_markers"]);
        markersEntry.Add(_options["always_show_markers"]);
        markersEntry.Add(new ContextMenuItemEntry(""));
        markersEntry.Add(_options["show_marker_names"]);
        markersEntry.Add(_options["show_marker_icons"]);
        markersEntry.Add(new ContextMenuItemEntry(""));

        if (_markerFiles.Count > 0)
        {
            foreach (WMapMarkerFile markerFile in _markerFiles)
            {
                var entry = new ContextMenuItemEntry
                (
                    string.Format(TazLang.Get("show_hide0"), markerFile.Name),
                    () =>
                    {
                        markerFile.Hidden = !markerFile.Hidden;

                            if (!markerFile.Hidden)
                            {
                                string hiddenFile = _hiddenMarkerFiles.FirstOrDefault(x => x.Equals(markerFile.Name));

                            if (!string.IsNullOrEmpty(hiddenFile))
                            {
                                _hiddenMarkerFiles.Remove(hiddenFile);
                            }
                        }
                        else
                        {
                            _hiddenMarkerFiles.Add(markerFile.Name);
                        }
                    },
                    true,
                    !markerFile.Hidden
                );

                _options[$"show_marker_{markerFile.Name}"] = entry;
                markersEntry.Add(entry);
            }
        }
        else
        {
            markersEntry.Add(new ContextMenuItemEntry(TazLang.Get("no_map_files")));
        }


        ContextMenu.Add(markersEntry);

        BuildContextMenuForZones(ContextMenu);

        var namesHpBarEntry = new ContextMenuItemEntry(TazLang.Get("names_healthbars"));
        namesHpBarEntry.Add(_options["show_your_name"]);
        namesHpBarEntry.Add(_options["show_your_healthbar"]);
        namesHpBarEntry.Add(_options["show_party_name"]);
        namesHpBarEntry.Add(_options["show_party_healthbar"]);
        namesHpBarEntry.Add(_options["hide_offscreen_names"]);

        ContextMenu.Add(namesHpBarEntry);

        ContextMenu.Add("", null);
        ContextMenu.Add(_options["goto_location"]);
        ContextMenu.Add(_options["pathfind_location"]);
        ContextMenu.Add(_options["flip_map"]);

        var doubleClickEntry = new ContextMenuItemEntry(TazLang.Get("map_doubleclick_action", "Double click action"));
        doubleClickEntry.Add(new ContextMenuItemEntry(TazLang.Get("map_doubleclick_toggle_lock", "Toggle lock state"),
            () => { SetDoubleClickAction(WorldMapDoubleClickAction.ToggleLock); }, true,
            _doubleClickAction == WorldMapDoubleClickAction.ToggleLock));
        doubleClickEntry.Add(new ContextMenuItemEntry(TazLang.Get("map_doubleclick_toggle_fullscreen", "Toggle fullscreen"),
            () => { SetDoubleClickAction(WorldMapDoubleClickAction.ToggleFullscreen); }, true,
            _doubleClickAction == WorldMapDoubleClickAction.ToggleFullscreen));
        ContextMenu.Add(doubleClickEntry);

        var freeView = new ContextMenuItemEntry(TazLang.Get("free_view"));
        freeView.Add(_options["free_view"]);

        for (int i = 0; i < MapLoader.MAPS_COUNT; i++)
            freeView.Add(_options[$"free_view_map_{i}"]);

        ContextMenu.Add(freeView);

        ContextMenu.Add("", null);
        ContextMenu.Add(_options["show_party_members"]);
        ContextMenu.Add(_options["show_corpse"]);
        ContextMenu.Add(_options["show_mobiles"]);
        ContextMenu.Add(_options["only_same_map_players"]);
        ContextMenu.Add(_options["show_multis"]);
        ContextMenu.Add(_options["show_coordinates"]);
        ContextMenu.Add(_options["show_resurrection_waypoints"]);
        ContextMenu.Add(_options["show_sextant_coordinates"]);
        ContextMenu.Add(_options["sextant_base_coordinates"]);
        ContextMenu.Add(_options["show_mouse_coordinates"]);
        ContextMenu.Add(_options["allow_positional_target"]);
        ContextMenu.Add("", null);
        ContextMenu.Add(_options["markers_manager"]);
        ContextMenu.Add(_options["add_marker_on_player"]);
        ContextMenu.Add("", null);
        ContextMenu.Add(_options["open_web_map"]);
        ContextMenu.Add(_options["auto_start_web_map"]);
        ContextMenu.Add(_options["enhanced_map"]);
        ContextMenu.Add(_options["enhanced_map_chat"]);

        if (_options.TryGetValue("send_alert", out ContextMenuItemEntry sendAlert))
            ContextMenu.Add(sendAlert);

        ContextMenu.Add(_options["reset_map_cache"]);
        ContextMenu.Add(_options["saveclose"]);
    }


    #region Update

    public override void Update()
    {
        base.Update();

        if (IsDisposed)
        {
            return;
        }

        if (_map.Index != World.MapIndex && !_freeView)
            ChangeMap(World.MapIndex);

        // Drop cached TTF TextBoxes that haven't been drawn recently so names/markers that
        // leave the view (or change) don't leak their layouts.
        if (_ttfTextBoxes.Count > 0)
            PurgeTtfTextBoxes();

        if (_isFullscreen)
        {
            // Keep the map filling the client window if it gets resized while fullscreen.
            int targetW = ScaleHelper.LogicalWindowWidth;
            int targetH = ScaleHelper.LogicalWindowHeight;

            if (Width != targetW || Height != targetH || X != 0 || Y != 0)
            {
                X = 0;
                Y = 0;
                ApplySize(targetW, targetH);
            }
        }

        World.WMapManager.RequestServerPartyGuildInfo();
    }

    public void ChangeMap(int index)
    {
        ClearMapCache();
        Client.Game.UO.FileManager.Maps.LoadMap(index, World.ClientFeatures.Flags.HasFlag(CharacterListFlags.CLF_UNLOCK_FELUCCA_AREAS));
        _map = new Map.Map(World, index);


        if(World.InGame)
        {
            if (_loadingTask is { Status: TaskStatus.Running })
                _loadingTask = _loadingTask.ContinueWith(_ => LoadMap(index, _map, _world));
            else
                _loadingTask = Task.Run(() => LoadMap(index, _map, _world));
        }
    }

    #endregion


    private Point RotatePoint(int x, int y, float zoom, int dist, float angle = 45f)
    {
        x = (int)(x * zoom);
        y = (int)(y * zoom);

        if (angle == 0.0f)
        {
            return new Point(x, y);
        }

        double cos = Math.Cos(dist * Math.PI / 4.0);
        double sin = Math.Sin(dist * Math.PI / 4.0);

        return new Point((int)Math.Round(cos * x - sin * y), (int)Math.Round(sin * x + cos * y));
    }

    private void AdjustPosition
    (
        int x,
        int y,
        int centerX,
        int centerY,
        out int newX,
        out int newY
    )
    {
        int offset = GetOffset(x, y, centerX, centerY);
        int currX = x;
        int currY = y;

        while (offset != 0)
        {
            if ((offset & 1) != 0)
            {
                currY = centerY;
                currX = x * currY / y;
            }
            else if ((offset & 2) != 0)
            {
                currY = -centerY;
                currX = x * currY / y;
            }
            else if ((offset & 4) != 0)
            {
                currX = centerX;
                currY = y * currX / x;
            }
            else if ((offset & 8) != 0)
            {
                currX = -centerX;
                currY = y * currX / x;
            }

            x = currX;
            y = currY;
            offset = GetOffset(x, y, centerX, centerY);
        }

        newX = x;
        newY = y;
    }

    private void CanvasToWorld
    (
        int a_x,
        int a_y,
        out int out_x,
        out int out_y
    )
    {
        // Scale width to Zoom
        float newWidth = Width / Zoom;
        float newHeight = Height / Zoom;

        // Scale mouse cords to Zoom
        float newX = a_x / Zoom;
        float newY = a_y / Zoom;

        // Rotate Cords if map fliped
        // x' = (x + y)/Sqrt(2)
        // y' = (y - x)/Sqrt(2)
        if (_flipMap)
        {
            float nw = (newWidth + newHeight) / 1.41f;
            float nh = (newHeight - newWidth) / 1.41f;
            newWidth = (int)nw;
            newHeight = (int)nh;

            float nx = (newX + newY) / 1.41f;
            float ny = (newY - newX) / 1.41f;
            newX = (int)nx;
            newY = (int)ny;
        }

        // Calulate Click cords to Map Cords
        // (x,y) = MapCenter - ScaeldMapWidth/2 + ScaledMouseCords
        out_x = _center.X - (int)(newWidth / 2) + (int)newX;
        out_y = _center.Y - (int)(newHeight / 2) + (int)newY;
    }

    private int GetOffset(int x, int y, int centerX, int centerY)
    {
        const int OFFSET = 0;

        if (y > centerY)
        {
            return 1;
        }

        if (y < -centerY)
        {
            return 2;
        }

        if (x > centerX)
        {
            return OFFSET + 4;
        }

        if (x >= -centerX)
        {
            return OFFSET;
        }

        return OFFSET + 8;
    }

    internal void HandlePositionTarget()
    {
        Point position = Mouse.Position;
        int x = position.X - X - ParentX;
        int y = position.Y - Y - ParentY;
        CanvasToWorld(x, y, out int xMap, out int yMap);
        World.TargetManager.Target
        (
            0,
            (ushort)xMap,
            (ushort)yMap,
            _map.GetTileZ(xMap, yMap)
        );
    }

    public override void Dispose()
    {
        SaveSettings();
        World.WMapManager.SetEnable(false);

        Client.Game.UO.GameCursor.IsDraggingCursorForced = false;

        // Stop any in-progress WorldMap navigation so the step-fail hook can't fire
        // against this gump after it's been disposed.
        if (_world?.Player?.Pathfinder != null)
        {
            if (_navStepFailedHandler != null)
                _world.Player.Pathfinder.OnComputedPathStepFailed -= _navStepFailedHandler;
            _world.Player.Pathfinder.StopAutoWalk();
        }
        _navStepFailedHandler = null;
        _navDest = null;
        _navPath = null;
        _navSegments = 0;

        // Dispose every cached TextBox so their layouts don't outlive the map gump.
        PurgeTtfTextBoxes(true);

        base.Dispose();
    }

    private void SetFont(int fontIndex)
    {
        _markerFontIndex = fontIndex;

        // Choosing a sprite-font style disables any active TTF font so both name and
        // marker rendering fall back to the shared DrawString path.
        if (UseTtfFont)
        {
            _ttfFont = string.Empty;
            PurgeTtfTextBoxes(true);
        }

        switch (fontIndex)
        {
            case 1:
                _markerFont = Fonts.Map1;

                break;

            case 2:
                _markerFont = Fonts.Map2;

                break;

            case 3:
                _markerFont = Fonts.Map3;

                break;

            case 4:
                _markerFont = Fonts.Map4;

                break;

            case 5:
                _markerFont = Fonts.Map5;

                break;

            case 6:
                _markerFont = Fonts.Map6;

                break;

            default:
                _markerFontIndex = 1;
                _markerFont = Fonts.Map1;

                break;
        }
    }

    /// <summary>
    /// Builds the "TTF Fonts" context menu. When a TTF font is selected every name and marker
    /// is rendered through TextBox (TrueType) instead of the sprite-font DrawString methods.
    /// The top of the menu holds a size increase/decrease submenu.
    /// </summary>
    private ContextMenuItemEntry BuildTtfFontMenu()
    {
        var ttfEntry = new ContextMenuItemEntry(TazLang.Get("map_ttf_fonts", "TTF Fonts"));

        var sizeEntry = new ContextMenuItemEntry(string.Format(TazLang.Get("map_ttf_font_size", "Font Size: {0}"), _ttfFontSize));
        sizeEntry.Add(new ContextMenuItemEntry(TazLang.Get("map_ttf_font_size_inc", "Increase (+)"), () => AdjustTtfFontSize(2)));
        sizeEntry.Add(new ContextMenuItemEntry(TazLang.Get("map_ttf_font_size_dec", "Decrease (-)"), () => AdjustTtfFontSize(-2)));
        ttfEntry.Add(sizeEntry);

        ttfEntry.Add(new ContextMenuItemEntry(""));

        // Turns TTF rendering off and returns to the sprite-font styles.
        ttfEntry.Add(new ContextMenuItemEntry(TazLang.Get("map_ttf_font_none", "None (use font style)"), () => SetTtfFont(string.Empty), true, !UseTtfFont));

        (string[] fontNames, _) = TrueTypeLoader.Instance.GetSortedFontNames();

        foreach (string fontName in fontNames)
        {
            string name = fontName;
            ttfEntry.Add(new ContextMenuItemEntry(name, () => SetTtfFont(name), true, string.Equals(_ttfFont, name, StringComparison.Ordinal)));
        }

        return ttfEntry;
    }

    private void SetTtfFont(string fontName)
    {
        fontName ??= string.Empty;

        if (string.Equals(_ttfFont, fontName, StringComparison.Ordinal))
            return;

        _ttfFont = fontName;
        PurgeTtfTextBoxes(true); // Cached boxes are baked with the old font, drop them all.
        SaveSettings();
    }

    private void AdjustTtfFontSize(int delta)
    {
        int newSize = Math.Clamp(_ttfFontSize + delta, TTF_FONT_SIZE_MIN, TTF_FONT_SIZE_MAX);

        if (newSize == _ttfFontSize)
            return;

        _ttfFontSize = newSize;
        PurgeTtfTextBoxes(true); // Size is baked into the layout, drop and rebuild on demand.
        SaveSettings();
        BuildContextMenu(); // Refresh the "Font Size: X" label.
    }

    /// <summary>
    /// Returns a cached TextBox for <paramref name="text"/>, creating one if necessary, and marks
    /// it as used this frame so it survives the next purge.
    /// </summary>
    private TextBox GetTtfTextBox(string text)
    {
        if (!_ttfTextBoxes.TryGetValue(text, out TextBox tb) || tb.IsDisposed)
        {
            tb = TextBox.GetOne
            (
                text,
                _ttfFont,
                _ttfFontSize,
                Color.White,
                new TextBox.RTLOptions { ConvertHtmlColors = false, SupportsCommands = false }
            );

            _ttfTextBoxes[text] = tb;
        }

        _ttfTextBoxLastUse[text] = Time.Ticks;

        return tb;
    }

    /// <summary>
    /// Disposes cached TextBoxes. When <paramref name="all"/> is true every box is disposed,
    /// otherwise only those not drawn within <see cref="TTF_TEXTBOX_TTL"/> milliseconds.
    /// </summary>
    private void PurgeTtfTextBoxes(bool all = false)
    {
        if (_ttfTextBoxes.Count == 0)
            return;

        List<string> toRemove = null;

        foreach (KeyValuePair<string, TextBox> kv in _ttfTextBoxes)
        {
            long lastUse = _ttfTextBoxLastUse.TryGetValue(kv.Key, out long t) ? t : 0;

            if (all || Time.Ticks - lastUse > TTF_TEXTBOX_TTL)
            {
                (toRemove ??= new List<string>()).Add(kv.Key);
            }
        }

        if (toRemove == null)
            return;

        foreach (string key in toRemove)
        {
            if (_ttfTextBoxes.TryGetValue(key, out TextBox tb))
                tb.Dispose();

            _ttfTextBoxes.Remove(key);
            _ttfTextBoxLastUse.Remove(key);
        }
    }

    private bool GetOptionValue(string key)
    {
        _options.TryGetValue(key, out ContextMenuItemEntry v);

        return v != null && v.IsSelected;
    }

    public void SetOptionValue(string key, bool v)
    {
        if (_options.TryGetValue(key, out ContextMenuItemEntry entry) && entry != null)
        {
            entry.IsSelected = v;
        }
    }


    public class WMapMarker
    {
        public string Name { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int MapId { get; set; }
        public Color Color { get; set; }
        public Texture2D MarkerIcon { get; set; }
        public string MarkerIconName { get; set; }
        public int ZoomIndex { get; set; }
        public string ColorName { get; set; }
    }

    public class WMapMarkerFile
    {
        public string Name { get; set; }
        public string FullPath { get; set; }
        public List<WMapMarker> Markers { get; set; }
        public bool Hidden { get; set; }
        public bool IsEditable { get; set; }
    }

    private class CurLoader
    {
        public static unsafe Texture2D CreateTextureFromICO_Cur(Stream stream)
        {
            byte[] buffer = System.Buffers.ArrayPool<byte>.Shared.Rent((int)stream.Length);

            try
            {
                stream.ReadExactly(buffer, 0, (int)stream.Length);

                var reader = new StackDataReader(buffer.AsSpan(0, (int)stream.Length));

                int bmp_pitch;
                int i, pad;
                SDL.SDL_Surface* surface;
                byte* bits;
                int expand_bmp;
                int max_col = 0;
                uint ico_of_s = 0;
                uint* palette = stackalloc uint[256];

                ushort bf_reserved, bf_type, bf_count;
                uint bi_size, bi_width, bi_height;
                ushort bi_planes, bi_bit_count;

                uint bi_compression, bi_size_image, bi_x_perls_per_meter, bi_y_perls_per_meter, bi_clr_used, bi_clr_important;

                bf_reserved = reader.ReadUInt16LE();
                bf_type = reader.ReadUInt16LE();
                bf_count = reader.ReadUInt16LE();

                for (i = 0; i < bf_count; i++)
                {
                    int b_width = reader.ReadUInt8();
                    int b_height = reader.ReadUInt8();
                    int b_color_count = reader.ReadUInt8();
                    byte b_reserver = reader.ReadUInt8();
                    ushort w_planes = reader.ReadUInt16LE();
                    ushort w_bit_count = reader.ReadUInt16LE();
                    uint dw_bytes_in_res = reader.ReadUInt32LE();
                    uint dw_image_offse = reader.ReadUInt32LE();

                    if (b_width == 0)
                    {
                        b_width = 256;
                    }

                    if (b_height == 0)
                    {
                        b_height = 256;
                    }

                    if (b_color_count == 0)
                    {
                        b_color_count = 256;
                    }

                    if (b_color_count > max_col)
                    {
                        max_col = b_color_count;
                        ico_of_s = dw_image_offse;
                    }
                }

                reader.Seek(ico_of_s);

                bi_size = reader.ReadUInt32LE();

                if (bi_size == 40)
                {
                    bi_width = reader.ReadUInt32LE();
                    bi_height = reader.ReadUInt32LE();
                    bi_planes = reader.ReadUInt16LE();
                    bi_bit_count = reader.ReadUInt16LE();
                    bi_compression = reader.ReadUInt32LE();
                    bi_size_image = reader.ReadUInt32LE();
                    bi_x_perls_per_meter = reader.ReadUInt32LE();
                    bi_y_perls_per_meter = reader.ReadUInt32LE();
                    bi_clr_used = reader.ReadUInt32LE();
                    bi_clr_important = reader.ReadUInt32LE();
                }
                else
                {
                    return null;
                }

                const int BI_RGB = 0;

                switch (bi_compression)
                {
                    case BI_RGB:

                        switch (bi_bit_count)
                        {
                            case 1:
                            case 4:
                                expand_bmp = bi_bit_count;
                                bi_bit_count = 8;

                                break;

                            case 8:
                                expand_bmp = 8;

                                break;

                            case 32:
                                expand_bmp = 0;

                                break;

                            default: return null;
                        }

                        break;

                    default: return null;
                }


                bi_height >>= 1;

                // surface = (SDL.SDL_Surface*)SDL.SDL_CreateRGBSurface
                // (
                //     0,
                //     (int)bi_width,
                //     (int)bi_height,
                //     32,
                //     0x00FF0000,
                //     0x0000FF00,
                //     0x000000FF,
                //     0xFF000000
                // );
                //Pretty sure its abgr8888
                surface = (SDL.SDL_Surface*)SDL.SDL_CreateSurface((int)bi_width, (int)bi_height, SDL.SDL_PixelFormat.SDL_PIXELFORMAT_ABGR8888);
                // If issues arrise later, change to this and convert back down lower in method:
                //surface = (SDL.SDL_Surface*)SDL.SDL_CreateSurface((int)bi_width, (int)bi_height, SDL.SDL_PixelFormat.SDL_PIXELFORMAT_BGRA8888);

                if (bi_bit_count <= 8)
                {
                    if (bi_clr_used == 0)
                    {
                        bi_clr_used = (uint)(1 << bi_bit_count);
                    }

                    for (i = 0; i < bi_clr_used; i++)
                    {
                        palette[i] = reader.ReadUInt32LE();
                    }
                }

                bits = (byte*)(surface->pixels + surface->h * surface->pitch);

                switch (expand_bmp)
                {
                    case 1:
                        bmp_pitch = (int)(bi_width + 7) >> 3;
                        pad = bmp_pitch % 4 != 0 ? 4 - bmp_pitch % 4 : 0;

                        break;

                    case 4:
                        bmp_pitch = (int)(bi_width + 1) >> 1;
                        pad = bmp_pitch % 4 != 0 ? 4 - bmp_pitch % 4 : 0;

                        break;

                    case 8:
                        bmp_pitch = (int)bi_width;
                        pad = bmp_pitch % 4 != 0 ? 4 - bmp_pitch % 4 : 0;

                        break;

                    default:
                        bmp_pitch = (int)bi_width * 4;
                        pad = 0;

                        break;
                }


                while (bits > (byte*)surface->pixels)
                {
                    bits -= surface->pitch;

                    switch (expand_bmp)
                    {
                        case 1:
                        case 4:
                        case 8:
                            {
                                byte pixel = 0;
                                int shift = 8 - expand_bmp;

                                for (i = 0; i < surface->w; i++)
                                {
                                    if (i % (8 / expand_bmp) == 0)
                                    {
                                        pixel = reader.ReadUInt8();
                                    }

                                    *((uint*)bits + i) = palette[pixel >> shift];
                                    pixel <<= expand_bmp;
                                }
                            }

                            break;

                        default:

                            for (int k = 0; k < surface->pitch; k++)
                            {
                                bits[k] = reader.ReadUInt8();
                            }

                            break;
                    }

                    if (pad != 0)
                    {
                        for (i = 0; i < pad; i++)
                        {
                            reader.ReadUInt8();
                        }
                    }
                }


                bits = (byte*)(surface->pixels + surface->h * surface->pitch);
                expand_bmp = 1;
                bmp_pitch = (int)(bi_width + 7) >> 3;
                pad = bmp_pitch % 4 != 0 ? 4 - bmp_pitch % 4 : 0;

                while (bits > (byte*)surface->pixels)
                {
                    byte pixel = 0;
                    int shift = 8 - expand_bmp;

                    bits -= surface->pitch;

                    for (i = 0; i < surface->w; i++)
                    {
                        if (i % (8 / expand_bmp) == 0)
                        {
                            pixel = reader.ReadUInt8();
                        }

                        *((uint*)bits + i) |= pixel >> shift != 0 ? 0 : 0xFF000000;

                        pixel <<= expand_bmp;
                    }

                    if (pad != 0)
                    {
                        for (i = 0; i < pad; i++)
                        {
                            reader.ReadUInt8();
                        }
                    }
                }

                //Since it is intially created as argb8888 I don't think we need this
                //surface = (SDL.SDL_Surface*)INTERNAL_convertSurfaceFormat((IntPtr)surface);

                int len = surface->w * surface->h * 4;
                byte* pixels = (byte*)surface->pixels;

                for (i = 0; i < len; i += 4, pixels += 4)
                {
                    if (pixels[3] == 0)
                    {
                        pixels[0] = 0;
                        pixels[1] = 0;
                        pixels[2] = 0;
                    }
                }

                var texture = new Texture2D(Client.Game.GraphicsDevice, surface->w, surface->h);
                texture.SetDataPointerEXT(0, new Rectangle(0, 0, surface->w, surface->h), surface->pixels, len);

                //SDL.SDL_FreeSurface((IntPtr)surface);
                SDL.SDL_DestroySurface((IntPtr)surface);

                reader.Release();

                return texture;
            }
            finally
            {
                System.Buffers.ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        // private static unsafe IntPtr INTERNAL_convertSurfaceFormat(IntPtr surface)
        // {
        //     IntPtr result = surface;
        //     SDL.SDL_Surface* surPtr = (SDL.SDL_Surface*)surface;
        //     SDL.SDL_PixelFormat* pixelFormatPtr = (SDL.SDL_PixelFormat*)surPtr->format;
        //
        //     // SurfaceFormat.Color is SDL_PIXELFORMAT_ABGR8888
        //     if (pixelFormatPtr->format != SDL.SDL_PIXELFORMAT_ABGR8888)
        //     {
        //         // Create a properly formatted copy, free the old surface
        //         result = SDL.SDL_ConvertSurfaceFormat(surface, SDL.SDL_PIXELFORMAT_ABGR8888, 0);
        //         SDL.SDL_FreeSurface(surface);
        //     }
        //
        //     return result;
        // }
    }

    #region Loading

    private static void LoadMap(int mapIndex, Map.Map map, World world)
    {
        if (mapIndex < 0 || mapIndex > MapLoader.MAPS_COUNT)
            return;

        _mapLoading = 1;

        // The PNG lock only guards the CPU-side generation. GPU operations
        // (Dispose + FromStream) are dispatched to the main/render thread AFTER the
        // lock is released, to avoid deadlock: holding the lock while blocking on
        // BubblingInvokeOnMainThread could deadlock if the main thread also tries to
        // acquire the same lock. _mapLoading stays 1 until the texture is recreated so
        // UpdateWorldMapChunk does not write into a texture that is being disposed.
        try
        {
            string fileMapPath;
            lock (Map.Map.GetMapPngLock())
            {
                fileMapPath = Map.Map.GenerateMapPng(mapIndex, map, world);
            }

            if (!string.IsNullOrEmpty(fileMapPath) && File.Exists(fileMapPath))
            {
                _mapPngFilePath = fileMapPath;
                MainThreadQueue.BubblingInvokeOnMainThread(() =>
                {
                    _mapTexture?.Dispose();
                    using FileStream stream = File.OpenRead(fileMapPath);
                    _mapTexture = Texture2D.FromStream(Client.Game.GraphicsDevice, stream);
                    GameActions.Print(TazLang.Get("world_map_loaded"), 0x48);
                });
            }
            else
            {
                Log.Error($"Failed to generate map PNG for map {mapIndex}");
            }
        }
        catch (ThreadInterruptedException)
        {
        }
        finally
        {
            _mapLoading = 0;
        }
    }

    public unsafe Task UpdateWorldMapChunk(int mapBlockX, int mapBlockY, uint[] bufferBlock)
    {
        if (_mapLoading == 1 || _mapTexture == null || _mapTexture.IsDisposed)
        {
            return Task.CompletedTask;
        }

        return Task.Run
        (
            () =>
            {
                const int OFFSET_PIX = 2;
                const int OFFSET_PIX_HALF = OFFSET_PIX / 2;

                // Adjust map coordinates based on the block to reload
                // Multiply by 8 to get the actual map coordinate
                int startMapX = (mapBlockX << 3) + OFFSET_PIX_HALF;
                int startMapY = (mapBlockY << 3) + OFFSET_PIX_HALF;

                int blockWidth = 8;
                int blockHeight = 8;

                // Clamp block size if near the right or bottom border
                if (startMapX + blockWidth > _mapTexture.Width)
                    blockWidth = _mapTexture.Width - startMapX;
                if (startMapY + blockHeight > _mapTexture.Height)
                    blockHeight = _mapTexture.Height - startMapY;

                if (blockWidth > 0 && blockHeight > 0)
                {
                    fixed (uint* pixels = &bufferBlock[0])
                    {
                        _mapTexture.SetDataPointerEXT(0, new Rectangle(startMapX, startMapY, blockWidth, blockHeight), (IntPtr)pixels, sizeof(uint) * blockWidth * blockHeight);
                    }
                }
            }
        );
    }

    public static void ClearMapCache() => Map.Map.ClearMapPngCache();

    public static Texture2D GetMapTextureForMap() => _mapTexture;

    public static string GetMapPngPath() => _mapPngFilePath;

    public static async Task LoadMapTextureForMap(int mapIndex)
    {
        if (mapIndex < 0 || mapIndex > MapLoader.MAPS_COUNT)
        {
            Utility.Logging.Log.Warn($"Invalid map index for texture load: {mapIndex}");
            return;
        }

        if (!World.Instance.InGame)
        {
            Utility.Logging.Log.Warn("Cannot load map texture: not in game");
            return;
        }

        try
        {
            Utility.Logging.Log.Info($"Loading/generating map texture for map {mapIndex}...");

            // Generate the PNG file on a background thread using Map.GenerateMapPng
            string generatedMapPath = await Task.Run(() =>
            {
                var map = new Map.Map(World.Instance, mapIndex);
                return Map.Map.GenerateMapPng(mapIndex, map, World.Instance);
            });

            // Now load the texture from the generated PNG on the main thread.
            // After Task.Run above, we're on a thread pool thread, so dispatch back.
            if (!string.IsNullOrEmpty(generatedMapPath) && File.Exists(generatedMapPath))
            {
                _mapPngFilePath = generatedMapPath;
                MainThreadQueue.BubblingInvokeOnMainThread(() =>
                {
                    _mapTexture?.Dispose();
                    using FileStream stream = File.OpenRead(generatedMapPath);
                    _mapTexture = Texture2D.FromStream(Client.Game.GraphicsDevice, stream);
                    Utility.Logging.Log.Info($"Map texture loaded successfully for map {mapIndex}");
                });
            }
            else
            {
                Utility.Logging.Log.Error($"Failed to generate map texture for map {mapIndex}");
            }
        }
        catch (Exception ex)
        {
            Utility.Logging.Log.Error($"Failed to load map texture for map {mapIndex}: {ex.Message}");
        }
    }

    public class ZonesFileZoneData
    {
        public string Label { get; set; }

        public string Color { get; set; }

        public List<List<int>> Polygon { get; set; }
    }

    public class ZonesFile
    {
        public int MapIndex { get; set; }
        public List<ZonesFileZoneData> Zones { get; set; }
    }

    private class Zone
    {
        public string Label;
        public Color Color;
        public Rectangle BoundingRectangle;
        public List<Point> Vertices;

        public Zone(ZonesFileZoneData data)
        {
            Label = data.Label;
            Color = _colorMap[data.Color];

            Vertices = new List<Point>();

            int xmin = int.MaxValue;
            int xmax = int.MinValue;
            int ymin = int.MaxValue;
            int ymax = int.MinValue;

            foreach (List<int> rawPoint in data.Polygon)
            {
                var p = new Point(rawPoint[0], rawPoint[1]);

                if (p.X < xmin) xmin = p.X;
                if (p.X > xmax) xmax = p.X;
                if (p.Y < ymin) ymin = p.Y;
                if (p.Y > ymax) ymax = p.Y;

                Vertices.Add(p);
            }

            BoundingRectangle = new Rectangle(xmin, ymin, xmax - xmin, ymax - ymin);
        }
    }

    private class ZoneSet
    {
        public int MapIndex;
        public List<Zone> Zones = new List<Zone>();
        public bool Hidden = false;
        public string NiceFileName;

        public ZoneSet(ZonesFile zf, string filename, bool hidden)
        {
            MapIndex = zf.MapIndex;
            foreach (ZonesFileZoneData data in zf.Zones)
            {
                Zones.Add(new Zone(data));
            }

            Hidden = hidden;
            NiceFileName = MakeNiceFileName(filename);
        }

        public static string MakeNiceFileName(string filename) =>
            // Yes, we invoke the same method twice, because our filenames have two layers of extension
            // we want to strip off (.zones.json)
            Path.GetFileNameWithoutExtension(Path.GetFileNameWithoutExtension(filename));
    }

    private class ZoneSets
    {
        public Dictionary<string, ZoneSet> ZoneSetDict { get; } = new Dictionary<string, ZoneSet>();

        public void AddZoneSetByFileName(World world, string filename, bool hidden)
        {
            try
            {
                ZonesFile zf = System.Text.Json.JsonSerializer.Deserialize(File.ReadAllText(filename), ZonesJsonContext.Default.ZonesFile);
                ZoneSetDict[filename] = new ZoneSet(zf, filename, hidden);
                GameActions.Print(world, string.Format(TazLang.Get("map_zone_file_loaded"), ZoneSetDict[filename].NiceFileName), 0x3A /* yellow green */);
            }
            catch (Exception ee)
            {
                Log.Error($"{ee}");
                if (CUOEnviroment.Debug)
                {
                    GameActions.Print(world, ee.ToString());
                }
            }
        }

        public IEnumerable<Zone> GetZonesForMapIndex(int mapIndex)
        {
            foreach (KeyValuePair<string, ZoneSet> entry in ZoneSetDict)
            {
                if (entry.Value.MapIndex != mapIndex)
                    continue;
                else if (entry.Value.Hidden)
                    continue;

                foreach (Zone zone in entry.Value.Zones)
                {
                    yield return zone;
                }
            }
        }

        public void Clear() => ZoneSetDict.Clear();
    }

    private void LoadZones()
    {
        Log.Trace("LoadZones()...");

        _zoneSets.Clear();

            List<string> zonefiles = new();
            foreach (string s in _mapFilesPath)
            {
                if(Directory.Exists(s))
                    zonefiles.AddRange(Directory.GetFiles(s, "*.zones.json"));
            }

        foreach (string filename in zonefiles)
        {
            bool shouldHide = !string.IsNullOrEmpty
            (
                _hiddenZoneFiles.FirstOrDefault(x => x.Contains(filename))
            );

            _zoneSets.AddZoneSetByFileName(World, filename, shouldHide);
        }
    }

    private bool ShouldDrawGrid() => (_showGridIfZoomed && Zoom >= 4);

    private void ImportMapFile()
    {
        // Copy the chosen marker file into this server's marker directory
        // (Data/<ServerName>/MapMarkers) so it is picked up by LoadMarkers.
        string targetDir = Path.Combine(CUOEnviroment.ExecutablePath, "Data", FileSystemHelper.RemoveInvalidChars(World.Instance.ServerName), "MapMarkers");

        FileSelector.ShowFileBrowser
        (
            World,
            FileSelectorType.File,
            null,
            new[] { "map", "csv", "xml" },
            (selectedFile) =>
            {
                if (string.IsNullOrEmpty(selectedFile) || !File.Exists(selectedFile))
                {
                    return;
                }

                try
                {
                    Directory.CreateDirectory(targetDir);

                    string destination = Path.Combine(targetDir, Path.GetFileName(selectedFile));
                    File.Copy(selectedFile, destination, true);

                    GameActions.Print(World, string.Format(TazLang.Get("map_import_map_file_success", "Imported map file: {0}"), Path.GetFileName(selectedFile)), 0x2A);

                    LoadMarkers();
                    BuildContextMenu();
                }
                catch (Exception e)
                {
                    Log.Error($"Failed to import map file: {e}");
                    GameActions.Print(World, TazLang.Get("map_import_map_file_failed", "Failed to import map file."), 0x21);
                }
            },
            TazLang.Get("map_import_map_file", "Import Map File")
        );
    }

    private void LoadMarkers()
    {
        if (!World.InGame)
            return;

        _mapMarkersLoaded = false;

        // Also implicitly ignored hidden/system files
        var dirEnumOptions = new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive };

        GameActions.Print(World, TazLang.Get("loading_world_map_markers"), 0x2A);

        foreach (Texture2D t in _markerIcons.Values)
            if (t is { IsDisposed: false })
                t.Dispose();

        if (!File.Exists(UserMarkersFilePath))
            using (File.Create(UserMarkersFilePath)) { }

        _markerIcons.Clear();
        _markerIconPaths.Clear();

        List<string> mapIconPaths = [];
        List<string> mapIconPathsPngJpg = [];
        foreach (string s in _mapIconsPath)
        {
            bool add = Directory.Exists(s);
            if (!add)
                try
                {
                    Directory.CreateDirectory(s);
                    add = true;
                }
                catch { }

            if (!add) continue;

            mapIconPaths.AddRange(Directory.GetFiles(s, "*.cur", dirEnumOptions));
            mapIconPaths.AddRange(Directory.GetFiles(s, "*.ico", dirEnumOptions));
            mapIconPathsPngJpg.AddRange(Directory.GetFiles(s, "*.png", dirEnumOptions));
            mapIconPathsPngJpg.AddRange(Directory.GetFiles(s, "*.jpg", dirEnumOptions));
        }

        foreach (string icon in mapIconPaths)
            TryRegisterMarkerIconFile(icon, CurLoader.CreateTextureFromICO_Cur);

        Func<Stream, Texture2D> fromImageStream = stream => Texture2D.FromStream(Client.Game.GraphicsDevice, stream);

        foreach (string icon in mapIconPathsPngJpg)
            TryRegisterMarkerIconFile(icon, fromImageStream);

        List<string> mapFiles = [UserMarkersFilePath];

        foreach (string s in _mapFilesPath)
        {
            bool add = Directory.Exists(s);
            if (!add)
                try
                {
                    Directory.CreateDirectory(s);
                    add = true;
                }
                catch { }

            if (!add)
                continue;

            mapFiles.AddRange(Directory.GetFiles(s, "*.map", dirEnumOptions));
            mapFiles.AddRange(Directory.GetFiles(s, "*.csv", dirEnumOptions));
            mapFiles.AddRange(Directory.GetFiles(s, "*.xml", dirEnumOptions));
        }

        _markerFiles.Clear();

        foreach (string mapFile in mapFiles)
            if (!string.IsNullOrWhiteSpace(mapFile) && File.Exists(mapFile))
                _markerFiles.Add(LoadMarkerFile(mapFile));

        BuildContextMenu();

        int count = 0;

        foreach (WMapMarkerFile file in _markerFiles)
            count += file.Markers.Count;

        _mapMarkersLoaded = true;

        GameActions.Print(World, string.Format(TazLang.Get("world_map_markers_loaded0"), count), 0x2A);
    }

    /// <summary>
    ///     Reads one marker file with the parser its extension calls for.
    /// </summary>
    /// <remarks>
    ///     A file that cannot be read or parsed at all - truncated XML, a locked file - is reported
    ///     and returned empty rather than thrown, so one bad file cannot cost the player every
    ///     marker file behind it. Such a file is also left non-editable: its markers are not in
    ///     memory, and a save would write that emptiness back over the real contents.
    /// </remarks>
    /// <param name="mapFilePath">Full path of the marker file to read.</param>
    /// <returns>The marker file, holding whatever markers could be read.</returns>
    private WMapMarkerFile LoadMarkerFile(string mapFilePath)
    {
        var markerFile = new WMapMarkerFile
        {
            Hidden = false,
            Name = Path.GetFileNameWithoutExtension(mapFilePath),
            FullPath = mapFilePath,
            Markers = [],
            IsEditable = false
        };

        string hiddenFile = _hiddenMarkerFiles.FirstOrDefault(x => x.Contains(markerFile.Name));

        if (!string.IsNullOrEmpty(hiddenFile))
            markerFile.Hidden = true;

        int skippedMarkers = 0;

        try
        {
            skippedMarkers = ReloadMarkerFile(markerFile);
        }
        catch (Exception e)
        {
            Log.Error($"Failed to load marker file {mapFilePath}: {e}");
            GameActions.Print(World, string.Format(TazLang.Get("marker_file_load_failed0"), Path.GetFileName(mapFilePath)), Constants.HUE_WARN);

            markerFile.Markers = [];
            markerFile.IsEditable = false;

            return markerFile;
        }

        if (markerFile.Markers.Count > 0)
            GameActions.Print(World, $"..{Path.GetFileName(mapFilePath)} ({markerFile.Markers.Count})", 0x2B);

        if (skippedMarkers > 0)
            GameActions.Print(World, $"..{Path.GetFileName(mapFilePath)}: skipped {skippedMarkers} malformed marker line(s), see log for details",
                Constants.HUE_WARN);

        return markerFile;
    }

    /// <summary>
    ///     Re-reads one marker file from disk into <paramref name="markerFile" />, using the parser its
    ///     extension calls for and resolving every icon against the loaded icon set.
    /// </summary>
    /// <remarks>
    ///     Markers are replaced on the instance the caller already holds, not on a fresh one: the world
    ///     map draws from that list and open windows hold the same object. This is also how a file is
    ///     refreshed after something rewrote it on disk, such as the <c>.map</c> facet-format
    ///     conversion.
    /// </remarks>
    /// <param name="markerFile">File to refill; its <see cref="WMapMarkerFile.FullPath" /> must be set.</param>
    /// <returns>Number of marker lines that were malformed and skipped.</returns>
    /// <exception cref="Exception">
    ///     The file could not be read or parsed. Callers decide whether that is fatal to loading.
    /// </exception>
    internal static int ReloadMarkerFile(WMapMarkerFile markerFile)
    {
        string mapFileExtension = Path.GetExtension(markerFile.FullPath);

        int skippedMarkers;

        if (mapFileExtension.Equals(".xml", StringComparison.OrdinalIgnoreCase)) // Ultima Mapper
        {
            markerFile.Markers = LoadXmlMarkers(markerFile.FullPath, out skippedMarkers);
            markerFile.IsEditable = false;
        }
        else if (mapFileExtension.Equals(".map", StringComparison.OrdinalIgnoreCase)) //UOAM
        {
            markerFile.Markers = UoamMarkerParser.LoadFile(markerFile.FullPath, out skippedMarkers);
            markerFile.IsEditable = false;

            foreach (WMapMarker uoamMarker in markerFile.Markers)
                uoamMarker.MarkerIcon = ResolveMarkerIcon(uoamMarker.MarkerIconName);
        }
        else if (mapFileExtension.Equals(".usr", StringComparison.OrdinalIgnoreCase))
        {
            markerFile.Markers = LoadUserMarkers(out skippedMarkers);
            markerFile.IsEditable = true;
        }
        else //CSV x,y,mapindex,name of marker,iconname,color,zoom
        {
            // CSV files share the exact same line format as user markers (.usr),
            // so they can be edited and saved back to their own path losslessly.
            markerFile.IsEditable = true;
            markerFile.Markers = LoadCsvMarkers(markerFile.FullPath, out skippedMarkers);
        }

        return skippedMarkers;
    }

    /// <summary>
    /// Registers a loaded marker icon, replacing any icon with the same name. The same icon name
    /// can exist in multiple search directories (for example a global icon and a server-specific
    /// override), so later directories take precedence. The replaced texture must be disposed or
    /// every reload leaks GPU memory.
    /// </summary>
    /// <param name="texture">
    ///     The decoded icon. The decoders report an unsupported file by returning null rather than
    ///     throwing, and such a file must not evict the icon a previous directory registered under
    ///     the same name.
    /// </param>
    /// <param name="iconPath">Full path the icon was read from.</param>
    private static void RegisterMarkerIcon(Texture2D texture, string iconPath)
    {
        if (texture == null)
        {
            Log.Error($"Marker icon {iconPath} could not be decoded, keeping any icon already registered under its name");
            return;
        }

        string iconKey = MarkerIconKey.Normalize(Path.GetFileNameWithoutExtension(iconPath));

        if (_markerIcons.TryGetValue(iconKey, out Texture2D existing))
        {
            if (existing != null && !existing.IsDisposed)
            {
                existing.Dispose();
            }

            _markerIcons[iconKey] = texture;
        }
        else
        {
            _markerIcons.Add(iconKey, texture);
        }

        _markerIconPaths[iconKey] = iconPath;
    }

    /// <summary>
    ///     Reads one icon file and registers the texture it holds, containing any failure to that icon.
    /// </summary>
    /// <remarks>
    ///     The bytes are buffered because the texture loaders seek, and the file may have gone away
    ///     between enumeration and open - a single unreadable icon must not cost the caller every
    ///     later icon or marker file.
    /// </remarks>
    /// <param name="iconPath">Full path of the icon file.</param>
    /// <param name="createTexture">Builds the texture from the icon's buffered bytes.</param>
    private static void TryRegisterMarkerIconFile(string iconPath, Func<Stream, Texture2D> createTexture)
    {
        try
        {
            using var fileStream = new FileStream(iconPath, FileMode.Open, FileAccess.Read);
            using var buffer = new MemoryStream();

            fileStream.CopyTo(buffer);
            buffer.Seek(0, SeekOrigin.Begin);

            RegisterMarkerIcon(createTexture(buffer), iconPath);
        }
        catch (Exception e)
        {
            Log.Error($"Failed to load marker icon {iconPath}: {e}");
        }
    }

    private void AddMarkerOnPlayer()
    {
        if (!World.InGame)
        {
            return;
        }

        var entryDialog = new EntryDialog(World, 250, 150, TazLang.Get("enter_marker_name"), SaveMakerOnPlayer)
        {
            CanCloseWithRightClick = true
        };

        UIManager.Add(entryDialog);
    }

    private void SaveMakerOnPlayer(string markerName)
    {
        if (!World.InGame)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(markerName))
        {
            GameActions.Print(World, TazLang.Get("invalid_marker_name"), 0x2A);
        }

        string markerColor = "blue";
        string markerIcon = "";
        int markerZoomLevel = 3;

        string markerCsv = $"{World.Player.X},{World.Player.Y},{_map.Index},{markerName},{markerIcon},{markerColor},{markerZoomLevel}";

        using (FileStream fileStream = File.Open(UserMarkersFilePath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Write))
        using (var streamWriter = new StreamWriter(fileStream))
        {
            streamWriter.BaseStream.Seek(0, SeekOrigin.End);
            streamWriter.WriteLine(markerCsv);
        }

        var mapMarker = new WMapMarker
        {
            X = World.Player.X,
            Y = World.Player.Y,
            Color = GetColor(markerColor),
            ColorName = markerColor,
            MapId = _map.Index,
            MarkerIconName = markerIcon,
            Name = markerName,
            ZoomIndex = markerZoomLevel
        };

        if (!string.IsNullOrWhiteSpace(mapMarker.MarkerIconName) && _markerIcons.TryGetValue(mapMarker.MarkerIconName, out Texture2D markerIconTexture))
        {
            mapMarker.MarkerIcon = markerIconTexture;
        }

        WMapMarkerFile mapMarkerFile = _markerFiles.FirstOrDefault(x => x.FullPath == UserMarkersFilePath);

        mapMarkerFile?.Markers.Add(mapMarker);
    }

    public void AddUserMarker(string markerName, int x, int y, int map, string color = "yellow")
    {
        if (!World.InGame)
            return;

        if (string.IsNullOrWhiteSpace(markerName))
        {
            GameActions.Print(_world, TazLang.Get("invalid_marker_name"), 0x2A);
            return;
        }

        try
        {
            string markerCsv = $"{x},{y},{map},{markerName}, ,{color},4";

            using (FileStream fileStream = File.Open(UserMarkersFilePath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Write))
            using (var streamWriter = new StreamWriter(fileStream))
            {
                streamWriter.BaseStream.Seek(0, SeekOrigin.End);
                streamWriter.WriteLine(markerCsv);
            }
        }
        catch (Exception e)
        {
            Log.Error($"Error saving user marker: {e}");
            GameActions.Print(_world, "Failed to save user markers", 32);
        }

        var mapMarker = new WMapMarker
        {
            X = x,
            Y = y,
            Color = GetColor(color),
            ColorName = color,
            MapId = map,
            MarkerIconName = "",
            Name = markerName,
            ZoomIndex = 3
        };

        // Dead branch, hard-assigned empty here, will never be hit. Leaving as reference for later
        if (!string.IsNullOrWhiteSpace(mapMarker.MarkerIconName) && _markerIcons.TryGetValue(mapMarker.MarkerIconName, out Texture2D markerIconTexture))
            mapMarker.MarkerIcon = markerIconTexture;

        WMapMarkerFile mapMarkerFile = _markerFiles.FirstOrDefault(x => x.FullPath == UserMarkersFilePath);

        mapMarkerFile?.Markers.Add(mapMarker);
    }

    public void RemoveUserMarker(string markerName)
    {
        if (!World.InGame)
            return;

        WMapMarkerFile mapMarkerFile = _markerFiles.FirstOrDefault(x => x.FullPath == UserMarkersFilePath);

        if (mapMarkerFile == null)
            return;

        // Removal rewrites the whole file from memory, so it is only safe once the file actually
        // loaded - a file that failed to load is held empty and non-editable, and writing that
        // emptiness back would delete every marker still on disk.
        if (!mapMarkerFile.IsEditable)
        {
            GameActions.Print(_world, TazLang.Get("user_markers_not_loaded"), Constants.HUE_WARN);
            return;
        }

        // The file is rewritten from what should remain, and the in-memory list only follows once
        // that write lands - a failed write would otherwise drop the marker from the map while
        // leaving it on disk, and the next removal would not find it to retry.
        var remaining = mapMarkerFile.Markers.Where(m => !m.Name.Equals(markerName, StringComparison.Ordinal)).ToList();

        if (remaining.Count == mapMarkerFile.Markers.Count)
            return;

        try
        {
            using (var writer = new StreamWriter(UserMarkersFilePath, false))
                foreach (WMapMarker m in remaining)
                    writer.WriteLine(MarkerToCsvLine(m));
        }
        catch (Exception e)
        {
            Log.Error($"Error saving user marker: {e}");
            GameActions.Print(_world, "Failed to save user markers", 32);

            return;
        }

        // Removed in place: open marker gumps hold this very list, and swapping the reference
        // would leave them editing a detached copy.
        mapMarkerFile.Markers.RemoveAll(m => m.Name.Equals(markerName, StringComparison.Ordinal));
    }

    /// <summary>
    /// Reload User Markers File after Changes
    /// </summary>
    internal static void ReloadUserMarkers()
    {
        WMapMarkerFile userFile = _markerFiles.FirstOrDefault(f => f.Name == USER_MARKERS_FILE);
        userFile?.Markers = LoadUserMarkers();
    }

    /// <summary>
    ///     Finds the icon table key a marker's icon name actually resolves to.
    /// </summary>
    /// <remarks>
    ///     Both icon tables are filled by <see cref="RegisterMarkerIcon" /> under the same keys, so
    ///     every consumer resolves through here and none of them can disagree about which icon a
    ///     name means. Falls back to the first word of a multi-word name so icon sets assembled
    ///     while UOAM icon names were being cut at the first space (a <c>point.png</c> standing in
    ///     for "point of interest") keep resolving.
    /// </remarks>
    /// <param name="iconName">Raw icon name; may be null, padded or of any casing.</param>
    /// <param name="iconKey">The key both icon tables hold the icon under.</param>
    /// <returns>False when no icon matches the name.</returns>
    private static bool TryResolveIconKey(string iconName, out string iconKey)
    {
        iconKey = MarkerIconKey.Normalize(iconName);

        if (iconKey.Length == 0)
            return false;

        if (_markerIcons.ContainsKey(iconKey))
            return true;

        // A somewhat ugly heuristic - user's pre-existing config may have already stored
        // just the first word in the marker's name, due to previous issues with code.
        // This is a fallback to try and match to those configs.
        int firstSpace = iconKey.IndexOf(' ');

        if (firstSpace > 0 && _markerIcons.ContainsKey(iconKey[..firstSpace]))
        {
            iconKey = iconKey[..firstSpace];
            return true;
        }

        return false;
    }

    /// <summary>
    ///     Resolves a marker icon texture by name.
    /// </summary>
    /// <param name="iconName">Icon name as stored on the marker; may be null or empty.</param>
    /// <returns>The texture, or null when no icon matches.</returns>
    private static Texture2D ResolveMarkerIcon(string iconName) =>
        TryResolveIconKey(iconName, out string iconKey) ? _markerIcons[iconKey] : null;

    /// <summary>
    ///     Resolves the on-disk path of a marker icon by name, for consumers that need the icon's
    ///     bytes rather than its texture.
    /// </summary>
    /// <param name="iconName">Icon name as stored on the marker; may be null or empty.</param>
    /// <param name="iconPath">Full path of the icon file; null when no icon matches.</param>
    /// <returns>False when no icon matches the name.</returns>
    internal static bool TryGetMarkerIconPath(string iconName, out string iconPath)
    {
        if (TryResolveIconKey(iconName, out string iconKey))
            return _markerIconPaths.TryGetValue(iconKey, out iconPath);

        iconPath = null;
        return false;
    }

    /// <summary>
    ///     Loads markers from an Ultima Mapper <c>.xml</c> marker file.
    /// </summary>
    /// <remarks>
    ///     The <c>Facet</c> attribute is taken as a map index, as written. A marker missing any
    ///     coordinate attribute is dropped on its own rather than aborting the file, so one bad
    ///     element cannot cost the caller every later marker file. A failure of the reader itself
    ///     still propagates: the document is then unusable, and swallowing it per element would spin.
    /// </remarks>
    /// <param name="mapFilePath">Full path of the file to read.</param>
    /// <param name="skippedLines">Count of malformed marker elements that were dropped.</param>
    /// <returns>Markers in document order; empty when the file holds none.</returns>
    /// <exception cref="IOException">The file could not be read.</exception>
    /// <exception cref="XmlException">The document is not well-formed.</exception>
    private static List<WMapMarker> LoadXmlMarkers(string mapFilePath, out int skippedLines)
    {
        var markers = new List<WMapMarker>();
        skippedLines = 0;

        using var reader = new XmlTextReader(File.Open(mapFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));

        while (reader.Read())
        {
            // A closing </Marker> reports this same Name with no attributes, so it reads as a second,
            // malformed marker. Real files are self-closing, hence no NodeType check.
            if (!reader.Name.Equals("Marker"))
                continue;

            if (!TryReadIntAttribute(reader, "X", out int x)
                || !TryReadIntAttribute(reader, "Y", out int y)
                || !TryReadIntAttribute(reader, "Facet", out int mapIndex))
            {
                skippedLines++;
                Log.Warn(
                    $"Skipping malformed marker in {Path.GetFileName(mapFilePath)} at line {reader.LineNumber}: " +
                    "X, Y and Facet must all be present and integer"
                );

                continue;
            }

            var marker = new WMapMarker
            {
                X = x,
                Y = y,
                Name = reader.GetAttribute("Name"),
                MapId = mapIndex,
                Color = Color.White,
                ZoomIndex = 3
            };

            if (TryResolveIconKey(reader.GetAttribute("Icon"), out string iconKey))
            {
                marker.MarkerIcon = _markerIcons[iconKey];
                marker.MarkerIconName = iconKey;
            }

            markers.Add(marker);
        }

        return markers;
    }

    /// <summary>
    ///     Reads an integer attribute off the element the reader is positioned on.
    /// </summary>
    /// <param name="reader">Reader positioned on the element carrying the attribute.</param>
    /// <param name="attributeName">Attribute to read.</param>
    /// <param name="value">Parsed value; zero when the attribute is absent or not an integer.</param>
    /// <returns>False when the attribute is absent or not an integer.</returns>
    private static bool TryReadIntAttribute(XmlTextReader reader, string attributeName, out int value)
    {
        value = 0;
        string rawValue = reader.GetAttribute(attributeName);
        return rawValue != null && int.TryParse(rawValue, out value);
    }

    /// <summary>
    ///     Loads markers from a CSV marker file, shaped <c>x,y,mapIndex,name,icon,color[,zoom]</c>.
    /// </summary>
    /// <remarks>
    ///     The map index is a real client map index, unlike a UOAM <c>.map</c> facet, so it is used
    ///     as written. A blank line is skipped rather than ending the file: markers already read must
    ///     not be discarded, and a trailing blank line is ordinary in a hand-edited file.
    /// </remarks>
    /// <param name="mapFilePath">Full path of the file to read.</param>
    /// <param name="skippedLines">Count of malformed lines that were dropped.</param>
    /// <returns>Markers in file order; empty when the file holds none.</returns>
    /// <exception cref="IOException">The file could not be read.</exception>
    private static List<WMapMarker> LoadCsvMarkers(string mapFilePath, out int skippedLines)
    {
        var markers = new List<WMapMarker>();
        skippedLines = 0;

        using var reader = new StreamReader(File.Open(mapFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));

        while (!reader.EndOfStream)
        {
            string line = reader.ReadLine();

            if (string.IsNullOrEmpty(line))
                continue;

            string[] splits = line.Split(',');

            if (splits.Length <= 1)
                continue;

            WMapMarker marker;

            try
            {
                marker = new WMapMarker
                {
                    X = int.Parse(splits[0]),
                    Y = int.Parse(splits[1]),
                    MapId = int.Parse(splits[2]),
                    Name = splits[3],
                    MarkerIconName = MarkerIconKey.Normalize(splits[4]),
                    Color = GetColor(splits[5]),
                    // Kept alongside Color: the serializer writes ColorName back out, so leaving it
                    // null turns a saved marker's colour into an empty field that reloads as white.
                    ColorName = splits[5],
                    ZoomIndex = splits.Length == 7 ? int.Parse(splits[6]) : 3
                };
            }
            catch (Exception ex)
            {
                skippedLines++;
                Log.Warn($"Skipping malformed marker line in {Path.GetFileName(mapFilePath)}: \"{line}\" ({ex.Message})");
                continue;
            }

            marker.MarkerIcon = ResolveMarkerIcon(marker.MarkerIconName);

            markers.Add(marker);
        }

        return markers;
    }

    internal static List<WMapMarker> LoadUserMarkers() => LoadUserMarkers(out _);

    /// <summary>
    /// Load User Markers to List of Markers, reporting how many malformed lines were skipped.
    /// </summary>
    /// <param name="skippedLines">Number of malformed lines that were skipped.</param>
    /// <returns>List of loaded Markers</returns>
    internal static List<WMapMarker> LoadUserMarkers(out int skippedLines)
    {
        var tempList = new List<WMapMarker>();
        skippedLines = 0;

        using (var reader = new StreamReader(UserMarkersFilePath))
        {
            while (!reader.EndOfStream)
            {
                string line = reader.ReadLine();

                if (string.IsNullOrEmpty(line))
                {
                    continue;
                }

                string[] splits = line.Split(',');

                if (splits.Length <= 1)
                {
                    continue;
                }

                try
                {
                    tempList.Add(ParseMarker(splits));
                }
                catch (Exception ex)
                {
                    skippedLines++;
                    Log.Warn($"Skipping malformed marker line in {Path.GetFileName(UserMarkersFilePath)}: \"{line}\" ({ex.Message})");
                }
            }
        }

        return tempList;
    }

    #endregion

    #region Draw

    public override bool Draw(UltimaBatcher2D batcher, int x, int y)
    {
        if (IsDisposed || !IsVisible || !World.InGame)
        {
            return false;
        }

        if (!_isScrolling && !_freeView)
        {
            if (following != null)
            {
                _center.X = following.X;
                _center.Y = following.Y;
            }
            else
            {
                _center.X = World.Player.X;
                _center.Y = World.Player.Y;
            }
        }


        int gX = x + 4;
        int gY = y + 4;
        int gWidth = Width - 8;
        int gHeight = Height - 8;

        int centerX = _center.X + 1;
        int centerY = _center.Y + 1;

        int size = (int)Math.Max(gWidth * 1.75f, gHeight * 1.75f);

        int size_zoom = (int)(size / Zoom);
        int size_zoom_half = size_zoom >> 1;

        int halfWidth = gWidth >> 1;
        int halfHeight = gHeight >> 1;

        Vector3 hueVector = ShaderHueTranslator.GetHueVector(0);

        batcher.Draw
        (
            SolidColorTextureCache.GetTexture(Color.Black),
            new Rectangle
            (
                gX,
                gY,
                gWidth,
                gHeight
            ),
            hueVector
        );


        if (_mapLoading == 1)
        {
            if (batcher.ClipBegin(gX, gY, gWidth, gHeight))
            {
                ReadOnlySpan<char> str = "Please wait, I'm making the map file...".AsSpan();
                //str = str[..(str.Length - (int)_mapLoadingTime % 3)];

                //if (Time.Ticks > _mapLoadingTime)
                //    _mapLoadingTime = Time.Ticks + 1000;

                Vector2 strSize = Fonts.Bold.MeasureString(str);
                Vector2 pos = strSize * -0.5f;
                pos.X += gX + halfWidth;
                pos.Y += gY + halfHeight;
                batcher.DrawString(Fonts.Bold, str, pos, new Vector3(38, 1, 1));

                batcher.ClipEnd();
            }
        }
        else if (_mapTexture != null && !_mapTexture.IsDisposed)
        {
            if (batcher.ClipBegin(gX, gY, gWidth, gHeight))
            {
                var destRect = new Rectangle
                (
                    gX + halfWidth,
                    gY + halfHeight,
                    size,
                    size
                );

                var srcRect = new Rectangle
                (
                    centerX - size_zoom_half,
                    centerY - size_zoom_half,
                    size_zoom,
                    size_zoom
                );

                var origin = new Vector2
                (
                    srcRect.Width / 2f,
                    srcRect.Height / 2f
                );

                batcher.Draw
                (
                    _mapTexture,
                    destRect,
                    srcRect,
                    hueVector,
                    _flipMap ? Microsoft.Xna.Framework.MathHelper.ToRadians(45) : 0,
                    origin,
                    SpriteEffects.None,
                    0
                );

                float panicFlash = EnhancedMapManager.Instance.PanicFlashIntensity;

                if (panicFlash > 0f)
                {
                    batcher.Draw
                    (
                        SolidColorTextureCache.GetTexture(Color.Red),
                        new Rectangle(gX, gY, gWidth, gHeight),
                        ShaderHueTranslator.GetHueVector(0, false, panicFlash * PanicFlashMaxAlpha)
                    );
                }

                DrawAll
                (
                    batcher,
                    srcRect,
                    gX,
                    gY,
                    halfWidth,
                    halfHeight
                );

                DrawNavDestination(batcher, gX, gY, halfWidth, halfHeight);

                batcher.ClipEnd();
            }
        }

        //foreach (House house in World.HouseManager.Houses)
        //{
        //    foreach (Multi multi in house.Components)
        //    {
        //        batcher.Draw2D(Textures.GetTexture())
        //    }
        //}


        return base.Draw(batcher, x, y);
    }

    private bool IsOnPlayersMap(int mapIndex) => !_onlySameMapPlayers || mapIndex == World.MapIndex;

    private static bool IsOutsideMapView(Point rotatedPoint, int halfWidth, int halfHeight)
    {
        int centerX = halfWidth - 4;
        int centerY = halfHeight - 4;

        return rotatedPoint.X > centerX || rotatedPoint.X < -centerX
            || rotatedPoint.Y > centerY || rotatedPoint.Y < -centerY;
    }

    private void DrawAll(UltimaBatcher2D batcher, Rectangle srcRect, int gX, int gY, int halfWidth, int halfHeight)
    {
        foreach (Zone zone in _zoneSets.GetZonesForMapIndex(_map.Index))
        {
            if (zone.BoundingRectangle.Intersects(srcRect))
            {
                DrawZone(batcher, zone, gX, gY, halfWidth, halfHeight, Zoom);
            }
        }

        if (_showMultis)
        {
            foreach (House house in World.HouseManager.Houses)
            {
                Item item = World.Items.Get(house.Serial);

                if (item != null)
                {
                    DrawMulti
                    (
                        batcher,
                        house,
                        item.X,
                        item.Y,
                        gX,
                        gY,
                        halfWidth,
                        halfHeight,
                        Zoom
                    );
                }
            }
        }

        if (_showMarkers && _mapMarkersLoaded)
        {
            WMapMarker lastMarker = null;

            foreach (WMapMarkerFile file in _markerFiles)
            {
                if (file.Hidden)
                {
                    continue;
                }

                foreach (WMapMarker marker in file.Markers)
                {
                    if (DrawMarker
                    (
                        batcher,
                        marker,
                        gX,
                        gY,
                        halfWidth,
                        halfHeight,
                        Zoom
                    ))
                    {
                        lastMarker = marker;
                    }
                }
            }

            if (lastMarker != null)
            {
                DrawMarkerString(batcher, lastMarker, gX, gY, halfWidth, halfHeight);
            }
        }

        if (_gotoMarker != null)
        {
            DrawMarker
            (
                batcher,
                _gotoMarker,
                gX,
                gY,
                halfWidth,
                halfHeight,
                Zoom
            );
            if (_gotoMarker.MapId == World.Map.Index)
            {
                Point pdrot = RotatePoint(_gotoMarker.X - _center.X, _gotoMarker.Y - _center.Y, Zoom, 1, _flipMap ? 45f : 0f);
                pdrot.X += gX + halfWidth;
                pdrot.Y += gY + halfHeight;

                Point prot = RotatePoint(World.Player.X - _center.X, World.Player.Y - _center.Y, Zoom, 1, _flipMap ? 45f : 0f);
                prot.X += gX + halfWidth;
                prot.Y += gY + halfHeight;

                batcher.DrawLine
                (
                   SolidColorTextureCache.GetTexture(Color.YellowGreen),
                   new Vector2(pdrot.X - 2, pdrot.Y - 2),
                   new Vector2(prot.X, prot.Y),
                   ShaderHueTranslator.GetHueVector(0),
                   1,
                   0f
                );
            }
        }

        if (_showMobiles)
        {
            foreach (Mobile mob in World.Mobiles.Values)
            {
                if (mob == World.Player)
                {
                    continue;
                }

                if (mob.NotorietyFlag != NotorietyFlag.Ally)
                {
                    DrawMobile
                    (
                        batcher,
                        mob,
                        gX,
                        gY,
                        halfWidth,
                        halfHeight,
                        Zoom,
                        Color.Red,
                        useNotorietyHue: true
                    );
                }
                else
                {
                    if (mob != null && mob.Distance <= World.ClientViewRange)
                    {
                        WMapEntity wme = World.WMapManager.GetEntity(mob);

                        if (wme != null && wme.IsGuild)
                        {
                            if (string.IsNullOrEmpty(wme.Name) && !string.IsNullOrEmpty(mob.Name))
                            {
                                wme.Name = mob.Name;
                            }
                        }
                        else
                        {
                            DrawMobile
                            (
                                batcher,
                                mob,
                                gX,
                                gY,
                                halfWidth,
                                halfHeight,
                                Zoom,
                                Color.Lime,
                                true,
                                true,
                                _showGroupBar
                            );
                        }
                    }
                    else
                    {
                        WMapEntity wme = World.WMapManager.GetEntity(mob.Serial);

                        if (wme != null && wme.IsGuild && IsOnPlayersMap(wme.Map))
                        {
                            DrawWMEntity
                            (
                                batcher,
                                wme,
                                gX,
                                gY,
                                halfWidth,
                                halfHeight,
                                Zoom
                            );
                        }
                    }
                }
            }
        }

        foreach (WMapEntity wme in World.WMapManager.Entities.Values)
        {
            if (wme.IsGuild && !World.Party.Contains(wme.Serial) && IsOnPlayersMap(wme.Map))
            {
                DrawWMEntity
                (
                    batcher,
                    wme,
                    gX,
                    gY,
                    halfWidth,
                    halfHeight,
                    Zoom
                );
            }
        }

        DrawEnhancedMapUsers(batcher, gX, gY, halfWidth, halfHeight, Zoom);
        DrawEnhancedMapAlerts(batcher, gX, gY, halfWidth, halfHeight, Zoom);

        if (_showPartyMembers)
        {
            for (int i = 0; i < 10; i++)
            {
                PartyMember partyMember = World.Party.Members[i];

                if (partyMember != null && SerialHelper.IsValid(partyMember.Serial))
                {
                    Mobile mob = World.Mobiles.Get(partyMember.Serial);

                    if (mob != null && mob.Distance <= World.ClientViewRange)
                    {
                        WMapEntity wme = World.WMapManager.GetEntity(mob);

                        if (wme != null)
                        {
                            if (string.IsNullOrEmpty(wme.Name) && !string.IsNullOrEmpty(partyMember.Name))
                            {
                                wme.Name = partyMember.Name;
                            }
                        }

                        DrawMobile
                        (
                            batcher,
                            mob,
                            gX,
                            gY,
                            halfWidth,
                            halfHeight,
                            Zoom,
                            Color.Yellow,
                            _showGroupName,
                            true,
                            _showGroupBar
                        );
                    }
                    else
                    {
                        WMapEntity wme = World.WMapManager.GetEntity(partyMember.Serial);

                        if (wme != null && !wme.IsGuild && IsOnPlayersMap(wme.Map))
                        {
                            DrawWMEntity
                            (
                                batcher,
                                wme,
                                gX,
                                gY,
                                halfWidth,
                                halfHeight,
                                Zoom
                            );
                        }
                    }
                }
            }
        }

        if (_showCorpse && World.WMapManager._corpse != null)
        {
            DrawWMEntity
                (
                    batcher,
                    World.WMapManager._corpse,
                    gX,
                    gY,
                    halfWidth,
                    halfHeight,
                    Zoom
                );
            if (World.WMapManager._corpse.Map == World.Map.Index)
            {
                Point pdrot = RotatePoint(World.WMapManager._corpse.X - _center.X, World.WMapManager._corpse.Y - _center.Y, Zoom, 1, _flipMap ? 45f : 0f);
                pdrot.X += gX + halfWidth;
                pdrot.Y += gY + halfHeight;

                Point prot = RotatePoint(World.Player.X - _center.X, World.Player.Y - _center.Y, Zoom, 1, _flipMap ? 45f : 0f);
                prot.X += gX + halfWidth;
                prot.Y += gY + halfHeight;

                batcher.DrawLine
                (
                   SolidColorTextureCache.GetTexture(Color.YellowGreen),
                   new Vector2(pdrot.X - 2, pdrot.Y - 2),
                   new Vector2(prot.X, prot.Y),
                   ShaderHueTranslator.GetHueVector(0),
                   1,
                   0f
                );
            }

        }

        if (_showResurrectionWaypoints)
        {
            foreach (WMapEntity wme in World.WMapManager.Entities.Values)
            {
                if (wme.WaypointType == WaypointsType.Resurrection)
                {
                    DrawWMEntity(batcher, wme, gX, gY, halfWidth, halfHeight, Zoom);
                }
            }
        }

        if (_world.Player.Pathfinder.AutoWalking && World.Player.Pathfinder.PathSize > 0)
        {
            Point end = RotatePoint(World.Player.Pathfinder.EndPoint.X - _center.X, World.Player.Pathfinder.EndPoint.Y - _center.Y, Zoom, 1, _flipMap ? 45f : 0f);
            end.X += gX + halfWidth;
            end.Y += gY + halfHeight;
            Point start = RotatePoint(World.Player.X - _center.X, World.Player.Y - _center.Y, Zoom, 1, _flipMap ? 45f : 0f);
            start.X += gX + halfWidth;
            start.Y += gY + halfHeight;

            batcher.DrawLine(
                SolidColorTextureCache.GetTexture(Color.Green),
                new Vector2(end.X - 2, end.Y - 2),
                new Vector2(start.X, start.Y),
                ShaderHueTranslator.GetHueVector(0),
                1,
                0f
                );
        }

        DrawMobile
        (
            batcher,
            World.Player,
            gX,
            gY,
            halfWidth,
            halfHeight,
            Zoom,
            Color.White,
            _showPlayerName,
            false,
            _showPlayerBar
        );



        if (ShouldDrawGrid())
        {
            DrawGrid(batcher, srcRect, gX, gY, halfWidth, halfHeight, Zoom);
        }

        string coordinateLine = null;

        if (_showCoordinates)
        {
            coordinateLine = $"{World.Player.X}, {World.Player.Y}, {World.Player.Z} [{_zoomIndex}]";
            string text = coordinateLine;

            if (_showSextantCoordinates && Sextant.FormatString(new Point(World.Player.X, World.Player.Y), _map, out string sextantCoords))
                text += "\n" + sextantCoords;

            Vector3 hueVector = new(0f, 1f, 1f);

            batcher.DrawString(Fonts.Bold, text, gX + 6, gY + 6, hueVector);
            hueVector = ShaderHueTranslator.GetHueVector(0);
            batcher.DrawString(Fonts.Bold, text, gX + 5, gY + 5, hueVector);
        }

        DrawEnhancedMapStatus(batcher, gX, gY, coordinateLine);

        if (_showMouseCoordinates && _lastMousePosition != null)
        {
            CanvasToWorld(_lastMousePosition.Value.X, _lastMousePosition.Value.Y, out int mouseWorldX, out int mouseWorldY);

            string mouseCoordinateString = $"{mouseWorldX} {mouseWorldY}";

            if (_showSextantCoordinates && Sextant.FormatString(new Point(mouseWorldX, mouseWorldY), _map, out string sextantCoords))
                mouseCoordinateString += "\n" + sextantCoords;

            Vector2 size = Fonts.Regular.MeasureString(mouseCoordinateString);
            int mx = gX + 5;
            int my = gY + Height - (int)Math.Ceiling(size.Y) - 15;

            Vector3 hueVector = new(0f, 1f, 1f);

            batcher.DrawString
            (
                Fonts.Bold,
                mouseCoordinateString,
                mx + 1,
                my + 1,
                hueVector
            );

            hueVector = ShaderHueTranslator.GetHueVector(0);

            batcher.DrawString
            (
                Fonts.Bold,
                mouseCoordinateString,
                mx,
                my,
                hueVector
            );
        }
    }

    private void DrawMobile
    (
        UltimaBatcher2D batcher,
        Mobile mobile,
        int x,
        int y,
        int width,
        int height,
        float zoom,
        Color color,
        bool drawName = false,
        bool isparty = false,
        bool drawHpBar = false,
        bool useNotorietyHue = false
    )
    {
        Vector3 hueVector = ShaderHueTranslator.GetHueVector(0);

        int sx = mobile.X - _center.X;
        int sy = mobile.Y - _center.Y;

        Point rot = RotatePoint
        (
            sx,
            sy,
            zoom,
            1,
            _flipMap ? 45f : 0f
        );

        bool outsideView = IsOutsideMapView(rot, width, height);

        AdjustPosition
        (
            rot.X,
            rot.Y,
            width - 4,
            height - 4,
            out rot.X,
            out rot.Y
        );

        rot.X += x + width;
        rot.Y += y + height;

        const int DOT_SIZE = 4;
        const int DOT_SIZE_HALF = DOT_SIZE >> 1;

        if (rot.X < x)
        {
            rot.X = x;
        }

        if (rot.X > x + Width - 8 - DOT_SIZE)
        {
            rot.X = x + Width - 8 - DOT_SIZE;
        }

        if (rot.Y < y)
        {
            rot.Y = y;
        }

        if (rot.Y > y + Height - 8 - DOT_SIZE)
        {
            rot.Y = y + Height - 8 - DOT_SIZE;
        }

        // Color the dot by notoriety (matching the radar/minimap) when requested,
        // otherwise use the flat color passed in.
        Vector3 dotHueVector = useNotorietyHue
            ? ShaderHueTranslator.GetHueVector(Notoriety.GetHue(mobile.NotorietyFlag))
            : hueVector;

        batcher.Draw
        (
            SolidColorTextureCache.GetTexture(color),
            new Rectangle
            (
                rot.X - DOT_SIZE_HALF,
                rot.Y - DOT_SIZE_HALF,
                DOT_SIZE,
                DOT_SIZE
            ),
            dotHueVector
        );

        if (drawName && !string.IsNullOrEmpty(mobile.Name) && !(_hideOffscreenNames && outsideView))
        {
            TextBox ttfBox = UseTtfFont ? GetTtfTextBox(mobile.Name) : null;
            Vector2 size = ttfBox != null ? new Vector2(ttfBox.MeasuredSize.X, ttfBox.MeasuredSize.Y) : Fonts.Regular.MeasureString(mobile.Name);

            if (rot.X + size.X / 2 > x + Width - 8)
            {
                rot.X = x + Width - 8 - (int)(size.X / 2);
            }
            else if (rot.X - size.X / 2 < x)
            {
                rot.X = x + (int)(size.X / 2);
            }

            if (rot.Y + size.Y > y + Height)
            {
                rot.Y = y + Height - (int)size.Y;
            }
            else if (rot.Y - size.Y < y)
            {
                rot.Y = y + (int)size.Y;
            }

            int xx = (int)(rot.X - size.X / 2);
            int yy = (int)(rot.Y - size.Y);

            ushort nameHue = isparty ? (ushort)0x0034 : Notoriety.GetHue(mobile.NotorietyFlag);

            if (ttfBox != null)
            {
                ttfBox.Draw(batcher, xx + 1, yy + 1, Color.Black);
                ttfBox.Draw(batcher, xx, yy, TextBox.ConvertHueToColor(nameHue));
            }
            else
            {
                hueVector.X = 0;
                hueVector.Y = 1;

                batcher.DrawString
                (
                    Fonts.Regular,
                    mobile.Name,
                    xx + 1,
                    yy + 1,
                    hueVector
                );

                hueVector.X = nameHue;
                hueVector.Y = 1;
                hueVector.Z = 1;

                batcher.DrawString
                (
                    Fonts.Regular,
                    mobile.Name,
                    xx,
                    yy,
                    hueVector
                );
            }
        }

        if (drawHpBar)
        {
            int ww = mobile.HitsMax;

            if (ww > 0)
            {
                ww = mobile.Hits * 100 / ww;

                if (ww > 100)
                {
                    ww = 100;
                }
                else if (ww < 1)
                {
                    ww = 0;
                }
            }

            rot.Y += DOT_SIZE + 1;

            DrawHpBar(batcher, rot.X, rot.Y, ww);
        }
    }

    private bool DrawMarker
    (
        UltimaBatcher2D batcher,
        WMapMarker marker,
        int x,
        int y,
        int width,
        int height,
        float zoom
    )
    {
        if (marker.MapId != _map.Index)
        {
            return false;
        }

        // A marker's ZoomIndex is the minimum zoom at which it becomes fully visible;
        // below that it degrades to a small dot (or is skipped entirely when its color
        // is transparent). "Always show markers" overrides the gating so markers render
        // at every zoom level.
        bool zoomGated = _zoomIndex < marker.ZoomIndex && !_alwaysShowMarkers;

        if (zoomGated && marker.Color == Color.Transparent)
        {
            return false;
        }

            Vector3 hueVector = ShaderHueTranslator.GetHueVector(0, false, 1f);

        int sx = marker.X - _center.X;
        int sy = marker.Y - _center.Y;

        Point rot = RotatePoint
        (
            sx,
            sy,
            zoom,
            1,
            _flipMap ? 45f : 0f
        );

        rot.X += x + width;
        rot.Y += y + height;

        const int DOT_SIZE = 4;
        const int DOT_SIZE_HALF = DOT_SIZE >> 1;

        if (rot.X < x || rot.X > x + Width - 8 - DOT_SIZE || rot.Y < y || rot.Y > y + Height - 8 - DOT_SIZE)
        {
            return false;
        }

        bool showMarkerName = _showMarkerNames && !string.IsNullOrEmpty(marker.Name) && (_zoomIndex > 5 || _alwaysShowMarkers);
        bool drawSingleName = false;

        if (zoomGated || !_showMarkerIcons || marker.MarkerIcon == null)
        {
            batcher.Draw
            (
                SolidColorTextureCache.GetTexture(marker.Color),
                new Rectangle
                (
                    rot.X - DOT_SIZE_HALF,
                    rot.Y - DOT_SIZE_HALF,
                    DOT_SIZE,
                    DOT_SIZE
                ),
                hueVector
            );

            if (Mouse.Position.X >= rot.X - DOT_SIZE && Mouse.Position.X <= rot.X + DOT_SIZE_HALF &&
                Mouse.Position.Y >= rot.Y - DOT_SIZE && Mouse.Position.Y <= rot.Y + DOT_SIZE_HALF)
            {
                drawSingleName = true;
            }
        }
        else
        {
            batcher.Draw(marker.MarkerIcon, new Vector2(rot.X - (marker.MarkerIcon.Width >> 1), rot.Y - (marker.MarkerIcon.Height >> 1)), hueVector);

            if (!showMarkerName)
            {
                if (Mouse.Position.X >= rot.X - (marker.MarkerIcon.Width >> 1) &&
                    Mouse.Position.X <= rot.X + (marker.MarkerIcon.Width >> 1) &&
                    Mouse.Position.Y >= rot.Y - (marker.MarkerIcon.Height >> 1) &&
                    Mouse.Position.Y <= rot.Y + (marker.MarkerIcon.Height >> 1))
                {
                    drawSingleName = true;
                }
            }
        }

        if (showMarkerName)
        {
            DrawMarkerString(batcher, marker, x, y, width, height);

            drawSingleName = false;
        }

        return drawSingleName;
    }

    private void DrawMarkerString(UltimaBatcher2D batcher, WMapMarker marker, int x, int y, int width, int height)
    {
        if (string.IsNullOrEmpty(marker.Name))
            return;

        int sx = marker.X - _center.X;
        int sy = marker.Y - _center.Y;

        Point rot = RotatePoint
        (
            sx,
            sy,
            Zoom,
            1,
            _flipMap ? 45f : 0f
        );

        rot.X += x + width;
        rot.Y += y + height;

        TextBox ttfBox = UseTtfFont ? GetTtfTextBox(marker.Name) : null;
        Vector2 size = ttfBox != null ? new Vector2(ttfBox.MeasuredSize.X, ttfBox.MeasuredSize.Y) : _markerFont.MeasureString(marker.Name);

        if (rot.X + size.X / 2 > x + Width - 8)
        {
            rot.X = x + Width - 8 - (int)(size.X / 2);
        }
        else if (rot.X - size.X / 2 < x)
        {
            rot.X = x + (int)(size.X / 2);
        }

        if (rot.Y + size.Y > y + Height)
        {
            rot.Y = y + Height - (int)size.Y;
        }
        else if (rot.Y - size.Y < y)
        {
            rot.Y = y + (int)size.Y;
        }

        int xx = (int)(rot.X - size.X / 2);
        int yy = (int)(rot.Y - size.Y - 5);

        var hueVector = new Vector3(0f, 1f, 0.5f);

        batcher.Draw
        (
            SolidColorTextureCache.GetTexture(Color.Black),
            new Rectangle
            (
                xx - 2,
                yy - 2,
                (int)(size.X + 4),
                (int)(size.Y + 4)
            ),
            hueVector
        );

        if (ttfBox != null)
        {
            ttfBox.Draw(batcher, xx, yy, Color.White);
            return;
        }

        hueVector = new Vector3(0f, 1f, 1f);

        batcher.DrawString
        (
            _markerFont,
            marker.Name,
            xx + 1,
            yy + 1,
            hueVector
        );

        hueVector = ShaderHueTranslator.GetHueVector(0);

        batcher.DrawString
        (
            _markerFont,
            marker.Name,
            xx,
            yy,
            hueVector
        );
    }

    private void DrawNavDestination(UltimaBatcher2D batcher, int x, int y, int width, int height)
    {
        if (!_navDest.HasValue || _world.Player == null)
            return;

        long elapsed = Environment.TickCount64 - _navDestSetTime;

        // Auto-clear: player arrived within 3 tiles, after a 2-second grace period.
        if (elapsed > 2000)
        {
            int dx = _world.Player.X - _navDest.Value.X;
            int dy = _world.Player.Y - _navDest.Value.Y;

            if (dx * dx + dy * dy <= 9)
            {
                _navDest = null;
                _navPath = null;
                return;
            }

            // Also clear if pathfinding has fully stopped (cancelled or completed).
            if (!_world.Player.Pathfinder.AutoWalking)
            {
                _navDest = null;
                _navPath = null;
                return;
            }
        }

        Vector3 hueVector = ShaderHueTranslator.GetHueVector(0, false, 1f);
        Texture2D pathTex = SolidColorTextureCache.GetTexture(new Color(220, 220, 220));

        // Draw path as a series of small dots along the route (capped at ~200 dots).
        if (_navPath != null && _navPath.Count > 1)
        {
            int step = Math.Max(1, _navPath.Count / 200);
            const int DOT = 2;
            const int DOT_HALF = DOT / 2;

            for (int i = 0; i < _navPath.Count; i += step)
            {
                Point p = _navPath[i];
                int psx = p.X - _center.X;
                int psy = p.Y - _center.Y;
                Point prot = RotatePoint(psx, psy, Zoom, 1, _flipMap ? 45f : 0f);
                int pdx = prot.X + x + width;
                int pdy = prot.Y + y + height;

                if (pdx < x || pdx > x + Width - 8 - DOT || pdy < y || pdy > y + Height - 8 - DOT)
                    continue;

                batcher.Draw(pathTex, new Rectangle(pdx - DOT_HALF, pdy - DOT_HALF, DOT, DOT), hueVector);
            }
        }

        // Destination marker (small square).
        int sx = _navDest.Value.X - _center.X;
        int sy = _navDest.Value.Y - _center.Y;

        Point rot = RotatePoint(sx, sy, Zoom, 1, _flipMap ? 45f : 0f);
        int drawX = rot.X + x + width;
        int drawY = rot.Y + y + height;

        const int SIZE = 6;
        const int HALF = SIZE / 2;

        if (drawX < x || drawX > x + Width - 8 - SIZE || drawY < y || drawY > y + Height - 8 - SIZE)
            return;

        batcher.Draw(pathTex, new Rectangle(drawX - HALF, drawY - HALF, SIZE, SIZE), hueVector);
    }

    private void DrawMulti
    (
        UltimaBatcher2D batcher,
        House house,
        int multiX,
        int multiY,
        int x,
        int y,
        int width,
        int height,
        float zoom
    )
    {
        int sx = multiX - _center.X;
        int sy = multiY - _center.Y;
        int sW = Math.Abs(house.Bounds.Width - house.Bounds.X);
        int sH = Math.Abs(house.Bounds.Height - house.Bounds.Y);

        Point rot = RotatePoint
        (
            sx,
            sy,
            zoom,
            1,
            _flipMap ? 45f : 0f
        );


        rot.X += x + width;
        rot.Y += y + height;

        const int DOT_SIZE = 4;

        if (rot.X < x || rot.X > x + Width - 8 - DOT_SIZE || rot.Y < y || rot.Y > y + Height - 8 - DOT_SIZE)
        {
            return;
        }

        Vector3 hueVector = ShaderHueTranslator.GetHueVector(0);

        Texture2D texture = SolidColorTextureCache.GetTexture(Color.DarkGray);

        batcher.Draw
        (
            texture,
            new Rectangle
            (
                rot.X,
                rot.Y,
                (int)(sW * zoom),
                (int)(sH * zoom)
            ),
            null,
            hueVector,
            _flipMap ? Microsoft.Xna.Framework.MathHelper.ToRadians(45) : 0,
            new Vector2(0.5f, 0.5f),
            SpriteEffects.None,
            0
        );
    }

    private Vector2 WorldPointToGumpPoint(int wpx, int wpy, int x, int y, int width, int height, float zoom)
    {
        int sx = wpx - _center.X;
        int sy = wpy - _center.Y;

        Point rot = RotatePoint
        (
            sx,
            sy,
            zoom,
            1,
            _flipMap ? 45f : 0f
        );

        /* N.B. You don't want AdjustPosition() here if you want to draw rects
         * that extend beyond the gump's viewport without distoring them. */

        rot.X += x + width;
        rot.Y += y + height;

        return new Vector2(rot.X, rot.Y);
    }

    private void DrawZone
    (
        UltimaBatcher2D batcher,
        Zone zone,
        int x,
        int y,
        int width,
        int height,
        float zoom
    )
    {
        Vector3 hueVector = ShaderHueTranslator.GetHueVector(0);
        Texture2D texture = SolidColorTextureCache.GetTexture(zone.Color);

        //Vector2 topleft = new Vector2(10000, 10000), botright = Vector2.Zero;

        for (int i = 0, j = 1; i < zone.Vertices.Count; i++, j++)
        {
            if (j >= zone.Vertices.Count) j = 0;

            Vector2 start = WorldPointToGumpPoint(zone.Vertices[i].X, zone.Vertices[i].Y, x, y, width, height, zoom);
            Vector2 end = WorldPointToGumpPoint(zone.Vertices[j].X, zone.Vertices[j].Y, x, y, width, height, zoom);

            //if(start.X < topleft.X)
            //{
            //    topleft.X = start.X;
            //}

            //if(start.Y < topleft.Y)
            //{
            //    topleft.Y = start.Y;
            //}

            //if(end.X > botright.X)
            //{
            //    botright.X = end.X;
            //}
            //if (end.Y > botright.Y)
            //{
            //    botright.Y = end.Y;
            //}
            ////Handle drawing a label here

            batcher.DrawLine(texture, start, end, hueVector, 1, 0f);
        }
    }

    private void DrawGrid
    (
        UltimaBatcher2D batcher,
        Rectangle srcRect,
        int x,
        int y,
        int width,
        int height,
        float zoom
    )
    {
        const int GRID_SKIP = 8;
        Vector3 hueVector = ShaderHueTranslator.GetHueVector(0);
        Texture2D colorTexture = SolidColorTextureCache.GetTexture(_semiTransparentWhiteForGrid);

        batcher.SetBlendState(BlendState.Additive);

        for (int worldY = (srcRect.Y / GRID_SKIP) * GRID_SKIP; worldY < srcRect.Y + srcRect.Height; worldY += GRID_SKIP)
        {
            Vector2 start = WorldPointToGumpPoint(srcRect.X, worldY, x, y, width, height, zoom);
            Vector2 end = WorldPointToGumpPoint(srcRect.X + srcRect.Width, worldY, x, y, width, height, zoom);

            batcher.DrawLine(colorTexture, start, end, hueVector, 1, 0f);
        }

        for (int worldX = (srcRect.X / GRID_SKIP) * GRID_SKIP; worldX < srcRect.X + srcRect.Width; worldX += GRID_SKIP)
        {
            Vector2 start = WorldPointToGumpPoint(worldX, srcRect.Y, x, y, width, height, zoom);
            Vector2 end = WorldPointToGumpPoint(worldX, srcRect.Y + srcRect.Height, x, y, width, height, zoom);

            batcher.DrawLine(colorTexture, start, end, hueVector, 1, 0f);
        }

        batcher.SetBlendState(null);
    }

    private void DrawWMEntity
    (
        UltimaBatcher2D batcher,
        WMapEntity entity,
        int x,
        int y,
        int width,
        int height,
        float zoom
    )
    {
        bool isWaypoint = entity.WaypointType != WaypointsType.None;

        if (isWaypoint && entity.Map != _map.Index)
        {
            return;
        }

        Vector3 hueVector = ShaderHueTranslator.GetHueVector(0);

        ushort uohue;
        Color color;

        if (isWaypoint)
        {
            uohue = 0x0035;
            color = Color.Orange;
        }
        else if (entity.IsGuild)
        {
            uohue = 0x0044;
            color = Color.LimeGreen;
        }
        else
        {
            uohue = 0x0034;
            color = Color.Yellow;
        }

        if (!isWaypoint && entity.Map != _map.Index)
        {
            uohue = 992;
            color = Color.DarkGray;
        }

        int sx = entity.X - _center.X;
        int sy = entity.Y - _center.Y;

        Point rot = RotatePoint
        (
            sx,
            sy,
            zoom,
            1,
            _flipMap ? 45f : 0f
        );

        bool outsideView = IsOutsideMapView(rot, width, height);

        AdjustPosition
        (
            rot.X,
            rot.Y,
            width - 4,
            height - 4,
            out rot.X,
            out rot.Y
        );

        rot.X += x + width;
        rot.Y += y + height;

        const int DOT_SIZE = 4;
        const int DOT_SIZE_HALF = DOT_SIZE >> 1;

        if (rot.X < x)
        {
            rot.X = x;
        }

        if (rot.X > x + Width - 8 - DOT_SIZE)
        {
            rot.X = x + Width - 8 - DOT_SIZE;
        }

        if (rot.Y < y)
        {
            rot.Y = y;
        }

        if (rot.Y > y + Height - 8 - DOT_SIZE)
        {
            rot.Y = y + Height - 8 - DOT_SIZE;
        }

        batcher.Draw
        (
            SolidColorTextureCache.GetTexture(color),
            new Rectangle
            (
                rot.X - DOT_SIZE_HALF,
                rot.Y - DOT_SIZE_HALF,
                DOT_SIZE,
                DOT_SIZE
            ),
            hueVector
        );

        bool hovered = Mouse.Position.X >= rot.X - DOT_SIZE_HALF - 2 && Mouse.Position.X <= rot.X + DOT_SIZE_HALF + 2 &&
                       Mouse.Position.Y >= rot.Y - DOT_SIZE_HALF - 2 && Mouse.Position.Y <= rot.Y + DOT_SIZE_HALF + 2;

        bool showName = (isWaypoint ? hovered : _showGroupName) && !(_hideOffscreenNames && outsideView);

        if (showName)
        {
            string name = entity.Name ?? TazLang.Get("out_of_range");
            TextBox ttfBox = UseTtfFont ? GetTtfTextBox(name) : null;
            Vector2 size = ttfBox != null ? new Vector2(ttfBox.MeasuredSize.X, ttfBox.MeasuredSize.Y) : Fonts.Regular.MeasureString(name);

            if (rot.X + size.X / 2 > x + Width - 8)
            {
                rot.X = x + Width - 8 - (int)(size.X / 2);
            }
            else if (rot.X - size.X / 2 < x)
            {
                rot.X = x + (int)(size.X / 2);
            }

            if (rot.Y + size.Y > y + Height)
            {
                rot.Y = y + Height - (int)size.Y;
            }
            else if (rot.Y - size.Y < y)
            {
                rot.Y = y + (int)size.Y;
            }

            int xx = (int)(rot.X - size.X / 2);
            int yy = (int)(rot.Y - size.Y);

            if (ttfBox != null)
            {
                ttfBox.Draw(batcher, xx + 1, yy + 1, Color.Black);
                ttfBox.Draw(batcher, xx, yy, TextBox.ConvertHueToColor(uohue));
            }
            else
            {
                hueVector.X = 0;
                hueVector.Y = 1;

                batcher.DrawString
                (
                    Fonts.Regular,
                    name,
                    xx + 1,
                    yy + 1,
                    hueVector
                );

                hueVector = new Vector3(uohue, 1f, 1f);

                batcher.DrawString
                (
                    Fonts.Regular,
                    name,
                    xx,
                    yy,
                    hueVector
                );
            }
        }

        if (_showGroupBar && !isWaypoint)
        {
            rot.Y += DOT_SIZE + 1;
            DrawHpBar(batcher, rot.X, rot.Y, entity.HP);
        }
    }

    /// <summary>
    /// Marks the map's top-left corner while the EnhancedMap service is connected. Sits after the
    /// coordinate line when that line is drawn.
    /// </summary>
    /// <param name="batcher">Batcher for the current frame.</param>
    /// <param name="x">Map content origin X.</param>
    /// <param name="y">Map content origin Y.</param>
    /// <param name="coordinateLine">First line of the coordinate block, or null when coordinates are hidden.</param>
    private static void DrawEnhancedMapStatus(UltimaBatcher2D batcher, int x, int y, string coordinateLine)
    {
        if (!EnhancedMapManager.Instance.IsConnected)
            return;

        const string marker = "[E.M]";
        int markerX = x + 5;

        if (coordinateLine != null)
            markerX += (int)Math.Ceiling(Fonts.Bold.MeasureString(coordinateLine).X) + 4;

        batcher.DrawString(Fonts.Bold, marker, markerX + 1, y + 6, new Vector3(0f, 1f, 1f));
        batcher.DrawString(Fonts.Bold, marker, markerX, y + 5, ShaderHueTranslator.GetHueVector(EnhancedMapStatusHue));
    }

    /// <summary>
    /// Draws players sourced from the EnhancedMap service on the world map. They are not UO
    /// entities, so they cannot flow through <see cref="WorldMapEntityManager"/>; the coordinate
    /// transform mirrors <see cref="DrawWMEntity"/> instead.
    /// </summary>
    private void DrawEnhancedMapUsers(UltimaBatcher2D batcher, int x, int y, int width, int height, float zoom)
    {
        if (EnhancedMapManager.Config is not { Enabled: true } config)
            return;

        IReadOnlyDictionary<string, EnhancedMapRemoteUser> users = EnhancedMapManager.Instance.Users;

        if (users.Count == 0)
            return;

        Vector3 hueVector = ShaderHueTranslator.GetHueVector(0);

        const int DOT_SIZE = 4;
        const int DOT_SIZE_HALF = DOT_SIZE >> 1;

        foreach (EnhancedMapRemoteUser user in users.Values)
        {
            if (!IsOnPlayersMap(user.Map))
                continue;

            int sx = user.X - _center.X;
            int sy = user.Y - _center.Y;

            Point rot = RotatePoint(sx, sy, zoom, 1, _flipMap ? 45f : 0f);
            bool outsideView = IsOutsideMapView(rot, width, height);
            AdjustPosition(rot.X, rot.Y, width - 4, height - 4, out rot.X, out rot.Y);
            rot.X += x + width;
            rot.Y += y + height;

            if (user.Panic && user.Map == World.MapIndex && _map.Index == World.MapIndex && World.Player != null)
            {
                Point playerRot = RotatePoint(
                    World.Player.X - _center.X,
                    World.Player.Y - _center.Y,
                    zoom,
                    1,
                    _flipMap ? 45f : 0f
                );
                playerRot.X += x + width;
                playerRot.Y += y + height;

                batcher.DrawLine
                (
                    SolidColorTextureCache.GetTexture(Color.Red),
                    new Vector2(playerRot.X, playerRot.Y),
                    new Vector2(rot.X, rot.Y),
                    ShaderHueTranslator.GetHueVector(0),
                    1,
                    0f
                );
            }

            Color color = user.Map != _map.Index ? Color.DarkGray
                : user.IsDead ? Color.Gray
                : user.Flag == EnhancedMapProtocol.FlagPoisoned ? Color.LimeGreen
                : Color.Cyan;

            batcher.Draw
            (
                SolidColorTextureCache.GetTexture(color),
                new Rectangle(rot.X - DOT_SIZE_HALF, rot.Y - DOT_SIZE_HALF, DOT_SIZE, DOT_SIZE),
                hueVector
            );

            int barsTop = rot.Y + DOT_SIZE_HALF + 1;

            if (_showGroupName && !string.IsNullOrEmpty(user.Name) && !(_hideOffscreenNames && outsideView))
            {
                Vector2 size = Fonts.Regular.MeasureString(user.Name);

                if (rot.X + size.X / 2 > x + Width - 8)
                    rot.X = x + Width - 8 - (int)(size.X / 2);
                else if (rot.X - size.X / 2 < x)
                    rot.X = x + (int)(size.X / 2);

                hueVector = new Vector3(0, 1, 1);
                batcher.DrawString(Fonts.Regular, user.Name, (int)(rot.X - size.X / 2) + 1, rot.Y + 1, hueVector);

                hueVector = ShaderHueTranslator.GetHueVector(0);
                batcher.DrawString(Fonts.Regular, user.Name, (int)(rot.X - size.X / 2), rot.Y, hueVector);

                barsTop = rot.Y + (int)size.Y + 1;
            }

            if (config.ShowWorldMapBars)
                DrawStatusBars(batcher, rot.X, barsTop, user);
        }
    }

    /// <summary>
    /// Draws EnhancedMap alerts on the world map, sharing the coordinate transform of
    /// <see cref="DrawEnhancedMapUsers"/>. Alerts carry no facet, so they are drawn regardless of
    /// the map being viewed.
    /// </summary>
    private void DrawEnhancedMapAlerts(UltimaBatcher2D batcher, int x, int y, int width, int height, float zoom)
    {
        if (EnhancedMapManager.Config is not { Enabled: true })
            return;

        IReadOnlyDictionary<string, EnhancedMapAlert> alerts = EnhancedMapManager.Instance.Alerts;

        if (alerts.Count == 0)
            return;

        Vector3 hueVector = ShaderHueTranslator.GetHueVector(0);

        const int DOT_SIZE = 6;
        const int DOT_SIZE_HALF = DOT_SIZE >> 1;

        foreach (EnhancedMapAlert alert in alerts.Values)
        {
            int sx = alert.X - _center.X;
            int sy = alert.Y - _center.Y;

            Point rot = RotatePoint(sx, sy, zoom, 1, _flipMap ? 45f : 0f);
            AdjustPosition(rot.X, rot.Y, width - 4, height - 4, out rot.X, out rot.Y);
            rot.X += x + width;
            rot.Y += y + height;

            batcher.Draw
            (
                SolidColorTextureCache.GetTexture(Color.Red),
                new Rectangle(rot.X - DOT_SIZE_HALF, rot.Y - DOT_SIZE_HALF, DOT_SIZE, DOT_SIZE),
                hueVector
            );

            if (string.IsNullOrEmpty(alert.Name))
                continue;

            Vector2 size = Fonts.Regular.MeasureString(alert.Name);

            if (rot.X + size.X / 2 > x + Width - 8)
                rot.X = x + Width - 8 - (int)(size.X / 2);
            else if (rot.X - size.X / 2 < x)
                rot.X = x + (int)(size.X / 2);

            hueVector = new Vector3(0, 1, 1);
            batcher.DrawString(Fonts.Regular, alert.Name, (int)(rot.X - size.X / 2) + 1, rot.Y + 1, hueVector);

            hueVector = ShaderHueTranslator.GetHueVector(0);
            batcher.DrawString(Fonts.Regular, alert.Name, (int)(rot.X - size.X / 2), rot.Y, hueVector);
        }
    }

    /// <summary>
    /// Draws the compact HP, stamina and mana bars for an EnhancedMap user, stacked and centred on
    /// <paramref name="centerX"/> with the first bar's top at <paramref name="y"/>.
    /// </summary>
    private static void DrawStatusBars(UltimaBatcher2D batcher, int centerX, int y, EnhancedMapRemoteUser user)
    {
        const int BAR_WIDTH = 48;
        const int BAR_HEIGHT = 4;
        const int BAR_SPACING = 2;

        int left = centerX - BAR_WIDTH / 2;
        int step = BAR_HEIGHT + BAR_SPACING;

        DrawStatusBar(batcher, left, y, BAR_WIDTH, BAR_HEIGHT, user.Hits, user.MaxHits, Color.Red);
        DrawStatusBar(batcher, left, y + step, BAR_WIDTH, BAR_HEIGHT, user.Stamina, user.MaxStamina, Color.Yellow);
        DrawStatusBar(batcher, left, y + step * 2, BAR_WIDTH, BAR_HEIGHT, user.Mana, user.MaxMana, Color.CornflowerBlue);
    }

    /// <summary>Draws one outlined stat bar, filling it proportionally to <paramref name="current"/> / <paramref name="max"/>.</summary>
    private static void DrawStatusBar(UltimaBatcher2D batcher, int x, int y, int width, int height, int current, int max, Color color)
    {
        Vector3 hueVector = ShaderHueTranslator.GetHueVector(0);

        batcher.Draw
        (
            SolidColorTextureCache.GetTexture(Color.Black),
            new Rectangle(x - 1, y - 1, width + 2, height + 2),
            hueVector
        );

        batcher.Draw
        (
            SolidColorTextureCache.GetTexture(Color.DimGray),
            new Rectangle(x, y, width, height),
            hueVector
        );

        if (max <= 0)
            return;

        int fill = (int)(width * Math.Clamp((float)current / max, 0f, 1f));

        if (fill <= 0)
            return;

        batcher.Draw
        (
            SolidColorTextureCache.GetTexture(color),
            new Rectangle(x, y, fill, height),
            hueVector
        );
    }

    private void DrawHpBar(UltimaBatcher2D batcher, int x, int y, int hp)
    {
        Vector3 hueVector = ShaderHueTranslator.GetHueVector(0);

        const int BAR_MAX_WIDTH = 25;
        const int BAR_MAX_WIDTH_HALF = BAR_MAX_WIDTH / 2;

        const int BAR_MAX_HEIGHT = 3;
        const int BAR_MAX_HEIGHT_HALF = BAR_MAX_HEIGHT / 2;


        batcher.Draw
        (
            SolidColorTextureCache.GetTexture(Color.Black),
            new Rectangle
            (
                x - BAR_MAX_WIDTH_HALF - 1,
                y - BAR_MAX_HEIGHT_HALF - 1,
                BAR_MAX_WIDTH + 2,
                BAR_MAX_HEIGHT + 2
            ),
            hueVector
        );

        batcher.Draw
        (
            SolidColorTextureCache.GetTexture(Color.Red),
            new Rectangle
            (
                x - BAR_MAX_WIDTH_HALF,
                y - BAR_MAX_HEIGHT_HALF,
                BAR_MAX_WIDTH,
                BAR_MAX_HEIGHT
            ),
            hueVector
        );

        int max = 100;
        int current = hp;

        if (max > 0)
        {
            max = current * 100 / max;

            if (max > 100)
            {
                max = 100;
            }

            if (max > 1)
            {
                max = BAR_MAX_WIDTH * max / 100;
            }
        }

        batcher.Draw
        (
            SolidColorTextureCache.GetTexture(Color.CornflowerBlue),
            new Rectangle
            (
                x - BAR_MAX_WIDTH_HALF,
                y - BAR_MAX_HEIGHT_HALF,
                max,
                BAR_MAX_HEIGHT
            ),
            hueVector
        );
    }

    #endregion

    #region I/O

    public override void OnMouseUp(int x, int y, MouseButtonType button)
    {
        bool allowTarget = _allowPositionalTarget
                           && World.TargetManager.IsTargeting
                           && World.TargetManager.TargetingState is CursorTarget.Position or CursorTarget.Internal or CursorTarget.PreTarget;
        if (allowTarget && button == MouseButtonType.Left)
        {
            HandlePositionTarget();
        }

        if (button == MouseButtonType.Right && !Keyboard.Alt && !Keyboard.Shift && !Keyboard.Ctrl)
        {
            // Right-click opens the context menu (base shows it). Remember the clicked map
            // location for EnhancedMap alerts and rebuild so the menu reflects current state.
            CanvasToWorld(x, y, out _lastAlertWorld.X, out _lastAlertWorld.Y);
            BuildContextMenu();
        }

        if (button == MouseButtonType.Left && !Keyboard.Alt)
        {
            _isScrolling = false;
            if (!IsLocked)
            {
                CanMove = true;
            }
        }

        if (button == MouseButtonType.Left || button == MouseButtonType.Middle)
        {
            _lastScroll.X = _center.X;
            _lastScroll.Y = _center.Y;
        }

        if (button == MouseButtonType.Left && !Keyboard.Alt && !Keyboard.Ctrl && !Keyboard.Shift)
        {
            if (x > 10 && x < 120 && y > 10 && y < 25)
            {
                SDL.SDL_SetClipboardText($"{World.Player.X}, {World.Player.Y}, {World.Player.Z}");
                GameActions.Print("Copied player coords to clipboard.");
            }
        }

        Client.Game.UO.GameCursor.IsDraggingCursorForced = false;

        base.OnMouseUp(x, y, button);
    }

    public override void OnMouseDown(int x, int y, MouseButtonType button)
    {
        if (!Client.Game.UO.GameCursor.ItemHold.Enabled)
        {
            if (button == MouseButtonType.Left && HotKeys.IsPressed(HotKeyRegistrar.WorldMapMarkerId) && !Keyboard.Alt)
            {
                CanvasToWorld(x, y, out int wX, out int wY);

                WMapMarkerFile userFile = _markerFiles.Where(f => f.Name == USER_MARKERS_FILE).FirstOrDefault();
                if (userFile == null)
                    return;

                UserMarkersGump existingGump = UIManager.GetGump<UserMarkersGump>();
                existingGump?.Dispose();
                new UserMarkersGump(World, wX, wY, userFile.Markers, mapIndex: _map.Index);
                return;
            }

            if (button == MouseButtonType.Right && HotKeys.IsPressed(HotKeyRegistrar.WorldMapPathfindId) && !Keyboard.Alt)
            {
                CanvasToWorld(x, y, out int wX, out int wY);
                int mapIndex = _world.Map.Index;

                // The append modifier (Shift by default, rebindable) extends the active route:
                // search from the end of the current path to the new point and append the result
                // (A->B->C) instead of restarting from the player.
                bool append = HotKeys.IsPressed(HotKeyRegistrar.WorldMapPathfindAppendId)
                              && _navDest.HasValue
                              && _world.Player?.Pathfinder != null
                              && _world.Player.Pathfinder.AutoWalking;

                if (append)
                {
                    StartNavPath(mapIndex, _navPlannedEnd.X, _navPlannedEnd.Y, _navPlannedEndZ, wX, wY,
                                 firstAttempt: true, append: true);
                    return;
                }

                BeginFreshNavTo(mapIndex, wX, wY);
                return;
            }

            if (button == MouseButtonType.Left && (Keyboard.Alt || _freeView) || button == MouseButtonType.Middle)
            {
                if (x > 4 && x < Width - 8 && y > 4 && y < Height - 8)
                {
                    if (button == MouseButtonType.Middle)
                    {
                        FreeView = !FreeView;
                    }

                    if (FreeView)
                    {
                        _lastScroll.X = _center.X;
                        _lastScroll.Y = _center.Y;
                        _isScrolling = true;
                        CanMove = false;

                        Client.Game.UO.GameCursor.IsDraggingCursorForced = true;
                    }
                }

            }
        }

        base.OnMouseDown(x, y, button);
    }

    /// <summary>
    /// Starts a fresh pathfinding session from the player to (wX, wY) on the given map,
    /// replacing any route currently being walked. Shared by the right-click pathfind hotkey
    /// and the "Pathfind to location" context-menu option.
    /// </summary>
    public void BeginFreshNavTo(int mapIndex, int wX, int wY)
    {
        if (_world.Player == null)
            return;

        _navDest = new Point(wX, wY);
        _navDestSetTime = Environment.TickCount64;
        _navPath = null;
        _navPlannedEnd = new Point(wX, wY);
        _navPlannedEndZ = _world.Player.Z;
        _navSegments = 1;
        ClearGoToMarker();

        // Fresh nav session: clear any dynamic-block memory from a previous run,
        // reset the hook so a stale closure from an old session can't fire, and
        // stop any walk that may still be in progress.
        WorldMapPathfinder.ClearDynamicBlocks();
        if (_world.Player?.Pathfinder != null)
        {
            if (_navStepFailedHandler != null)
                _world.Player.Pathfinder.OnComputedPathStepFailed -= _navStepFailedHandler;
            _navStepFailedHandler = null;
            _world.Player.Pathfinder.StopAutoWalk();
        }
        _navReplansLeft = MaxNavReplans;

        StartNavPath(mapIndex, _world.Player.X, _world.Player.Y, _world.Player.Z, wX, wY,
                     firstAttempt: true, append: false);
    }

    /// <summary>
    /// Dispatches a WorldMapPathfinder search and hands the result to the walker.
    /// When <paramref name="append"/> is set the result is chained onto the route currently
    /// being walked (multi-segment A-&gt;B-&gt;C) instead of replacing it. For fresh (non-append)
    /// paths it registers an on-step-failed hook so dynamic obstacles get added to the
    /// dynamic-block set and the search retried up to MAX_NAV_REPLANS times.
    /// </summary>
    private void StartNavPath(int mapIndex, int startX, int startY, sbyte startZ, int destX, int destY, bool firstAttempt, bool append)
    {
        List<WorldMapPathfinder.HouseMultiSnapshot> houseMultis = BuildHouseMultiSnapshot();

        WorldMapPathfinder.FindPathAsync(mapIndex, startX, startY, startZ, destX, destY, 8, path =>
        {
            // The search runs on a worker thread and can complete after the player has left
            // the world or this gump has been closed, so the world state may be gone.
            if (IsDisposed || _world?.Player?.Pathfinder == null)
                return;

            if (path == null || path.Count == 0)
            {
                if (append)
                {
                    // Couldn't extend the route — leave the existing path intact.
                    GameActions.Print("Can't extend the path there.");
                    return;
                }

                if (firstAttempt)
                    GameActions.Print("Can't find a path there.");
                _navDest = null;
                _navPath = null;
                _navSegments = 0;
                return;
            }

            var pathPoints = new List<(int X, int Y, int Z, int Direction)>(path.Count);
            var navRender = new List<Point>(path.Count);
            foreach (WorldMapPathfinder.PathPoint p in path)
            {
                pathPoints.Add((p.X, p.Y, p.Z, p.Direction));
                navRender.Add(new Point(p.X, p.Y));
            }

            WorldMapPathfinder.PathPoint last = path[path.Count - 1];

            // Extend the active route without restarting the walk.
            if (append && _world.Player.Pathfinder.AppendComputedPath(pathPoints))
            {
                if (_navPath == null)
                    _navPath = navRender;
                else
                    _navPath.AddRange(navRender);

                _navDest = new Point(last.X, last.Y);
                _navDestSetTime = Environment.TickCount64;
                _navPlannedEnd = new Point(last.X, last.Y);
                _navPlannedEndZ = (sbyte)last.Z;
                _navSegments++;
                return;
            }

            // Fresh path (or an append that found nothing to attach to because the previous
            // route had already finished): replace whatever was there.
            _navPath = navRender;
            _navDest = new Point(last.X, last.Y);
            _navDestSetTime = Environment.TickCount64;
            _navPlannedEnd = new Point(last.X, last.Y);
            _navPlannedEndZ = (sbyte)last.Z;
            _navSegments = 1;

            // Unsubscribe any stale handler from a previous plan before registering the new one.
            if (_navStepFailedHandler != null)
                _world.Player.Pathfinder.OnComputedPathStepFailed -= _navStepFailedHandler;

            _navStepFailedHandler = (blockX, blockY) =>
            {
                // The gump can be closed or the player can leave the world between the
                // step failing and this callback running; nothing to replan then.
                if (IsDisposed || _world?.Player?.Pathfinder == null)
                {
                    _navStepFailedHandler = null;
                    _navDest = null;
                    _navPath = null;
                    _navSegments = 0;
                    return;
                }

                // Multi-segment routes can't be locally replanned around a block without
                // skipping waypoints, so a blocked step clears the entire route.
                if (_navSegments > 1)
                {
                    if (_navStepFailedHandler != null)
                        _world.Player.Pathfinder.OnComputedPathStepFailed -= _navStepFailedHandler;
                    _navStepFailedHandler = null;
                    _navDest = null;
                    _navPath = null;
                    _navSegments = 0;
                    return;
                }

                if (_navReplansLeft <= 0 || !_navDest.HasValue)
                {
                    _navDest = null;
                    _navPath = null;
                    _navSegments = 0;
                    return;
                }

                _navReplansLeft--;
                WorldMapPathfinder.MarkDynamicBlock(blockX, blockY);

                Point dest = _navDest.Value;
                StartNavPath(_world.Map.Index, _world.Player.X, _world.Player.Y, _world.Player.Z,
                             dest.X, dest.Y, firstAttempt: false, append: false);
            };
            _world.Player.Pathfinder.OnComputedPathStepFailed += _navStepFailedHandler;

            _world.Player.Pathfinder.StartComputedPath(pathPoints, run: true);
        }, houseMultis);
    }

    private List<WorldMapPathfinder.HouseMultiSnapshot> BuildHouseMultiSnapshot()
        => WorldMapPathfinder.CaptureHouseMultis(_world?.HouseManager);

    public override void OnMouseOver(int x, int y)
    {
        _lastMousePosition = new Point(x, y);

        Point offset = Mouse.LButtonPressed ? Mouse.LDragOffset : Mouse.MButtonPressed ? Mouse.MDragOffset : Point.Zero;

        if (_isScrolling && offset != Point.Zero)
        {
            _scroll.X = _scroll.Y = 0;

            if (Mouse.LButtonPressed)
            {
                _scroll.X = x - (Mouse.LClickPosition.X - X);
                _scroll.Y = y - (Mouse.LClickPosition.Y - Y);
            }
            else if (Mouse.MButtonPressed)
            {
                _scroll.X = x - (Mouse.MClickPosition.X - X);
                _scroll.Y = y - (Mouse.MClickPosition.Y - Y);
            }

            if (_scroll == Point.Zero)
            {
                return;
            }

            _scroll = RotatePoint
            (
                _scroll.X,
                _scroll.Y,
                1f / Zoom,
                -1,
                _flipMap ? 45f : 0f
            );

            _center.X = _lastScroll.X - _scroll.X;
            _center.Y = _lastScroll.Y - _scroll.Y;

            if (_center.X < 0)
            {
                _center.X = 0;
            }

            if (_center.Y < 0)
            {
                _center.Y = 0;
            }

            if (_center.X > Client.Game.UO.FileManager.Maps.MapsDefaultSize[_map.Index, 0])
            {
                _center.X = Client.Game.UO.FileManager.Maps.MapsDefaultSize[_map.Index, 0];
            }

            if (_center.Y > Client.Game.UO.FileManager.Maps.MapsDefaultSize[_map.Index, 1])
            {
                _center.Y = Client.Game.UO.FileManager.Maps.MapsDefaultSize[_map.Index, 1];
            }
        }
        else
        {
            base.OnMouseOver(x, y);
        }
    }

    public override void OnMouseWheel(MouseEventType delta)
    {
        if (delta == MouseEventType.WheelScrollUp)
        {
            _zoomIndex++;

            if (_zoomIndex >= _zooms.Length)
            {
                _zoomIndex = _zooms.Length - 1;
            }
        }
        else
        {
            _zoomIndex--;

            if (_zoomIndex < 0)
            {
                _zoomIndex = 0;
            }
        }


        base.OnMouseWheel(delta);
    }

    public override bool OnMouseDoubleClick(int x, int y, MouseButtonType button)
    {
        if (button != MouseButtonType.Left || _isScrolling || Keyboard.Alt)
        {
            return base.OnMouseDoubleClick(x, y, button);
        }

        switch (_doubleClickAction)
        {
            case WorldMapDoubleClickAction.ToggleFullscreen:
                ToggleFullscreen();
                break;

            case WorldMapDoubleClickAction.ToggleLock:
            default:
                SetLockStatus(!IsLocked);
                break;
        }

        return true;
    }

    private void SetDoubleClickAction(WorldMapDoubleClickAction action)
    {
        if (_doubleClickAction == action)
        {
            return;
        }

        _doubleClickAction = action;
        SaveSettings();
        BuildContextMenu();
    }

    private void ToggleFullscreen()
    {
        if (!_isFullscreen)
        {
            // Remember the current windowed bounds so we can restore them later.
            _preFullscreenBounds = new Rectangle(X, Y, Width, Height);
            _isFullscreen = true;

            X = 0;
            Y = 0;
            ApplySize(ScaleHelper.LogicalWindowWidth, ScaleHelper.LogicalWindowHeight);
        }
        else
        {
            _isFullscreen = false;

            X = _preFullscreenBounds.X;
            Y = _preFullscreenBounds.Y;
            ApplySize(_preFullscreenBounds.Width, _preFullscreenBounds.Height);
        }

        SaveSettings();
    }

    private void ApplySize(int width, int height)
    {
        Width = width;
        Height = height;
        ResizeWindow(new Point(Width, Height));
        OnResize();
    }

    protected override void OnMouseExit(int x, int y)
    {
        _lastMousePosition = null;
        base.OnMouseExit(x, y);
    }

    protected override void OnMove(int x, int y)
    {
        base.OnMove(x, y);
        _last_position.X = ScreenCoordinateX;
        _last_position.Y = ScreenCoordinateY;
    }

    #endregion

    #region Helpers


    /// <summary>
    /// Parser String to Marker
    /// </summary>
    /// <param name="splits">Array of string contain information about Marker</param>
    /// <returns>Marker</returns>
    internal static WMapMarker ParseMarker(string[] splits)
    {
        var marker = new WMapMarker
        {
            X = int.Parse(Truncate(splits[0], 4)),
            Y = int.Parse(Truncate(splits[1], 4)),
            MapId = int.Parse(splits[2]),
            Name = Truncate(splits[3], 25),
            MarkerIconName = MarkerIconKey.Normalize(splits[4]),
            Color = GetColor(Truncate(splits[5], 10)),
            ColorName = Truncate(splits[5], 10),
            ZoomIndex = splits.Length == 7 ? int.Parse(splits[6]) : 3
        };

        marker.MarkerIcon = ResolveMarkerIcon(marker.MarkerIconName);

        return marker;
    }

    /// <summary>
    /// Serialize a marker into the shared CSV line format used by both the user
    /// markers (.usr) file and editable .csv marker files:
    /// <c>X,Y,MapId,Name,Icon,Color,Zoom</c>. A marker with no meaningful zoom
    /// (freshly created/edited markers default to 0) falls back to the legacy 4,
    /// while real zoom values are preserved so a round-trip does not alter them.
    /// </summary>
    internal static string MarkerToCsvLine(WMapMarker m)
    {
        int zoom = m.ZoomIndex > 0 ? m.ZoomIndex : 4;
        return $"{m.X},{m.Y},{m.MapId},{m.Name},{m.MarkerIconName},{m.ColorName},{zoom}";
    }

    /// <summary>
    /// Truncate string to max length
    /// </summary>
    /// <param name="s">String</param>
    /// <param name="maxLen">Max Length</param>
    /// <returns>Truncated String</returns>
    private static string Truncate(string s, int maxLen) => s.Length > maxLen ? s.Remove(maxLen) : s;

    /// <summary>
    /// Map Color name to Color in XNA
    /// </summary>
    private static readonly Dictionary<string, Color> _colorMap = new Dictionary<string, Color>
        {
            { "red", Color.Red },
            { "green", Color.Green },
            { "blue", Color.Blue },
            { "purple", Color.Purple },
            { "black", Color.Black },
            { "yellow", Color.Yellow },
            { "white", Color.White },
            { "none", Color.Transparent },
        };

    /// <summary>
    /// Get Color for Texture by name
    /// </summary>
    /// <param name="name">Color name</param>
    /// <returns>Color in XNA (RGBA)</returns>
    public static Color GetColor(string name) => _colorMap.TryGetValue(name, out Color color) ? color : Color.White;
}

#endregion
