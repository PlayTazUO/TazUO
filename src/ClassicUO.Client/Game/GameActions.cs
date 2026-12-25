// SPDX-License-Identifier: BSD-2-Clause
using System;
using System.Threading.Tasks;
using ClassicUO.Common.Enums;
using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Managers.Hotkeys;
using ClassicUO.Game.Managers.SpellVisualRange;
using ClassicUO.Game.Managers.Structs;
using ClassicUO.Game.Scenes;
using ClassicUO.Game.UI;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.Game.UI.MyraWindows;
using ClassicUO.Input;
using ClassicUO.LegionScripting;
using ClassicUO.Network;
using ClassicUO.Utility;
using ClassicUO.Utility.Logging;
using Microsoft.Xna.Framework;
using static ClassicUO.Network.AsyncNetClient;

namespace ClassicUO.Game;

using NewOptionsWindow = UI.MyraWindows.Options.OptionsWindow;

internal static class GameActions
{
    public static int LastSpellIndex { get; set; } = 1;
    public static int LastSkillIndex { get; set; } = 1;


    internal static void ToggleWarMode(PlayerMobile player) => RequestWarMode(player, !player.InWarMode);

    internal static void RequestWarMode(PlayerMobile player, bool war)
    {
        if (!player.IsDead)
        {
            if (war && ProfileManager.GlobalSettings != null && ProfileManager.GlobalSettings.EnableMusic)
            {
                Client.Game.Audio.PlayMusic((RandomHelper.GetValue(0, 3) % 3) + 38, true);
            }
            else if (!war)
            {
                Client.Game.Audio.StopWarMusic();
            }
        }

        Socket.Send_ChangeWarMode(war);
    }

    /// <summary>
    ///
    /// </summary>
    /// <returns>False if no durability gump was open</returns>
    internal static bool CloseDurabilityGump() => UIManager.ForEach<DurabilitysGump>(g => g.Dispose());

    internal static void OpenDurabilityGump(World world) => UIManager.Add(new DurabilitysGump(world));

    internal static void OpenLegionScriptingGump(World world) => ScriptManagerWindow.Show();

    /// <summary>
    ///
    /// </summary>
    /// <returns>False if no script manager window was open</returns>
    internal static bool CloseLegionScriptingGump()
    {
        ScriptManagerWindow window = ScriptManagerWindow.Instance;

        if (window != null && window.IsVisible && !window.IsDisposed)
        {
            window.Dispose();
            return true;
        }

        return false;
    }

    /// <summary>
    ///
    /// </summary>
    /// <returns>False if no nearby loot gump was open</returns>
    internal static bool CloseNearbyLootGump()
    {
        Gump g = UIManager.GetGump<NearbyLootGump>();

        if (g != null)
        {
            g.Dispose();
            return true;
        }

        return false;
    }

    internal static void OpenNearbyLootGump(World world) => UIManager.Add(new NearbyLootGump(world));

    internal static void OpenMacroGump(World world, string name)
    {
        MacroGump macroGump = UIManager.GetGump<MacroGump>();

        macroGump?.Dispose();
        UIManager.Add(new MacroGump(world, name));
    }

    /// <summary>
    ///
    /// </summary>
    /// <param name="serial"></param>
    /// <returns>False if no paperdoll is open</returns>
    internal static bool ClosePaperdoll(World world, uint? serial = null)
    {
        serial ??= world.Player.Serial;
        Gump g;
        if (ProfileManager.CurrentProfile.UseModernPaperdoll)
            g = UIManager.GetGump<ModernPaperdoll>(serial);
        else
            g = UIManager.GetGump<PaperDollGump>(serial);

        if (g != null)
        {
            g.Dispose();
            return true;
        }
        return false;
    }

    internal static void OpenPaperdoll(World world, uint serial)
    {
        if (ProfileManager.CurrentProfile.UseModernPaperdoll && serial == world.Player.Serial)
        {
            ModernPaperdoll modernPaperdoll = UIManager.GetGump<ModernPaperdoll>(serial);
            if (modernPaperdoll == null)
                UIManager.Add(new ModernPaperdoll(world, serial));
            else
            {
                modernPaperdoll.RequestUpdateContents();
                modernPaperdoll.SetInScreen();
                modernPaperdoll.BringOnTop();
            }
        }
        else
        {
            PaperDollGump paperDollGump = UIManager.GetGump<PaperDollGump>(serial);

            if (paperDollGump == null)
            {
                    // Bitwish ORing 0x8000_0000 signals to the server to send the
                    // OpenPaperdoll packet for the player specifically.
                DoubleClickQueued(serial | 0x8000_0000);
            }
            else
            {
                if (paperDollGump.IsMinimized)
                {
                    paperDollGump.IsMinimized = false;
                }

                paperDollGump.RequestUpdateContents();
                paperDollGump.SetInScreen();
                paperDollGump.BringOnTop();
            }
        }
    }

    /// <summary>
    /// Closes the currently opened settings window.
    /// </summary>
    /// <returns>False if no settings are open</returns>
    internal static bool CloseSettings() => CloseSingletonGump<NewOptionsWindow>();

    private static bool CloseSingletonGump<TGump>() where TGump : class, IGui
    {
        TGump g = UIManager.GetGump<TGump>();
        if (g == null)
            return false;

        g.Dispose();
        return true;
    }

    /// <param name="page">
    /// Legacy page index from the options gump this window replaced. The indices have no counterpart
    /// in the current layout, so it is ignored; use <see cref="ShowNewOptionsGump(string[])"/> to open
    /// at a known location.
    /// </param>
    internal static void OpenSettings(World world, int page = 0) => ShowNewOptionsGump();

    /// <summary>
    /// Creates or opens the options window, optionally navigating straight to a location within it
    /// </summary>
    /// <param name="openAt">
    /// Breadcrumb segments to open at, outermost first, e.g. <c>Video</c>, <c>Lighting</c>. Segments
    /// past the deepest navigable boundary are ignored. Pass nothing to leave the window where it is.
    /// </param>
    public static void ShowNewOptionsGump(params string[] openAt)
    {
        NewOptionsWindow existing = UIManager.GetGump<NewOptionsWindow>();

        if (existing == null)
        {
            existing = new NewOptionsWindow();
            UIManager.Add(existing);
        }
        else
        {
            existing.BringOnTop();
        }

        if (openAt is { Length: > 0 })
            existing.NavigateTo(openAt);
    }

    internal static void OpenStatusBar(World world)
    {
        Client.Game.Audio.StopWarMusic();

        if (StatusGumpBase.GetStatusGump() == null)
        {
            UIManager.Add(StatusGumpBase.AddStatusGump(world, ProfileManager.CurrentProfile.StatusGumpPosition.X, ProfileManager.CurrentProfile.StatusGumpPosition.Y));
        }
    }

    /// <summary>
    ///
    /// </summary>
    /// <returns>False if no status gump open</returns>
    internal static bool CloseStatusBar()
    {
        Gump g = StatusGumpBase.GetStatusGump();
        if (g != null)
        {
            g.Dispose();
            return true;
        }

        return false;
    }

    internal static void OpenJournal(World world) => UIManager.Add(new ResizableJournal(world));

    /// <summary>
    ///
    /// </summary>
    /// <returns>False if no journals were open</returns>
    internal static bool CloseAllJournals()
    {
        Gump g = UIManager.GetGump<ResizableJournal>();

        bool status = g != null;

        while (g != null)
        {
            g.Dispose();
            g = UIManager.GetGump<ResizableJournal>();
        }

        return status;
    }

    /// <summary>
    ///
    /// </summary>
    /// <param name="type"></param>
    /// <returns>False if no spell books of that type were open</returns>
    internal static bool CloseSpellBook(SpellBookType type)
    {
        SpellbookGump g = UIManager.GetGump<SpellbookGump>();

        while (g != null)
        {
            if (g.SpellBookType == type)
            {
                g.Dispose();
                return true;
            }
            g = UIManager.GetGump<SpellbookGump>();
        }

        return false;
    }

    /// <summary>
    ///
    /// </summary>
    /// <returns>False if no skill gumps were open</returns>
    internal static bool CloseSkills()
    {
        Gump g;
        if (ProfileManager.CurrentProfile.StandardSkillsGump)

            g = UIManager.GetGump<StandardSkillsGump>();
        else
            g = UIManager.GetGump<SkillGumpAdvanced>();

        if (g != null)
        {
            g.Dispose();
            return true;
        }

        return false;
    }

    internal static void OpenSkills(World world)
    {
        if (ProfileManager.CurrentProfile.StandardSkillsGump)
        {
            StandardSkillsGump skillsGump = UIManager.GetGump<StandardSkillsGump>();

            if (skillsGump != null && skillsGump.IsMinimized)
            {
                skillsGump.IsMinimized = false;
            }
            else
            {
                world.SkillsRequested = true;
                Socket.Send_SkillsRequest(world.Player.Serial);
            }
        }
        else
        {
            SkillGumpAdvanced skillsGump = UIManager.GetGump<SkillGumpAdvanced>();

            if (skillsGump == null)
            {
                world.SkillsRequested = true;
                Socket.Send_SkillsRequest(world.Player.Serial);
            }
        }
    }

    /// <summary>
    ///
    /// </summary>
    /// <returns>False if no mini map open</returns>
    internal static bool CloseMiniMap()
    {
        Gump g = UIManager.GetGump<MiniMapGump>();

        if (g != null)
        {
            g.Dispose();
            return true;
        }

        return false;
    }

    internal static void OpenMiniMap(World world)
    {
        MiniMapGump miniMapGump = UIManager.GetGump<MiniMapGump>();

        if (miniMapGump == null)
        {
            UIManager.Add(new MiniMapGump(world));
        }
        else
        {
            miniMapGump.ToggleSize();
            miniMapGump.SetInScreen();
            miniMapGump.BringOnTop();
        }
    }

    internal static bool BandageSelf(World world)
    {
        Item bandage = world.Player.FindBandage();
        if (bandage != null)
        {
                // Record action for script recording
                ScriptRecorder.Instance.RecordBandageSelf();

            Socket.Send_TargetSelectedObject(bandage.Serial, world.Player.Serial);
            return true;
        }
        return false;
    }

    /// <summary>
    ///
    /// </summary>
    /// <returns>False if no world map is open</returns>
    internal static bool CloseWorldMap()
    {
        Gump g = UIManager.GetGump<WorldMapGump>();

        if (g != null)
        {
            g.Dispose();
            return true;
        }

        return false;
    }


    internal static void OpenWorldMap(World world)
    {
        WorldMapGump worldMap = UIManager.GetGump<WorldMapGump>();

        if (worldMap == null || worldMap.IsDisposed)
        {
            worldMap = new WorldMapGump(world);
            UIManager.Add(worldMap);
        }
        else
        {
            worldMap.BringOnTop();
            worldMap.SetInScreen();
        }
    }

    internal static void OpenWorldMapWebWindow()
    {
        MapWebServerManager server = MapWebServerManager.Instance;

        if (!server.IsRunning)
            _ = StartWebMapAndOpenBrowser(server);
        else
            OpenWebMapBrowser(server);
    }

    // Start is async because a client that cannot bind the port joins another client's
    // server instead; the browser is told this client's ID so the page can tell whether it
    // is the hosting client's viewer or a joined (remote) client's viewer.
    private static async Task StartWebMapAndOpenBrowser(MapWebServerManager server)
    {
        try
        {
            await server.Start();
        }
        catch (Exception ex)
        {
            Log.Error($"Failed to start web map server: {ex.Message}");
        }

        OpenWebMapBrowser(server);
    }

    private static void OpenWebMapBrowser(MapWebServerManager server)
    {
        string url = $"http://localhost:{server.Port}?self={Uri.EscapeDataString(server.ClientId)}";

        // Open browser
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Print(World.Instance, $"Failed to open browser: {ex.Message}", 0x21);
        }
    }

    /// <summary>
    ///
    /// </summary>
    /// <returns>False if no chat was open</returns>
    internal static bool CloseChat()
    {
        ChatWindow window = UIManager.GetGump<ChatWindow>();
        if (window != null)
        {
            window.Dispose();
            return true;
        }
        return false;
    }

    internal static void OpenChat(World world)
    {
        if (world.ChatManager.ChatIsEnabled == ChatStatus.Enabled)
        {
            ChatWindow chatWindow = UIManager.GetGump<ChatWindow>();

            if (chatWindow == null)
            {
                UIManager.Add(new ChatWindow(world));
            }
            else
            {
                chatWindow.SetInScreen();
                chatWindow.BringOnTop();
            }
        }
        else if (world.ChatManager.ChatIsEnabled == ChatStatus.EnabledUserRequest)
        {
            ChatGumpChooseName chatGump = UIManager.GetGump<ChatGumpChooseName>();

            if (chatGump == null)
            {
                UIManager.Add(new ChatGumpChooseName(world));
            }
            else
            {
                chatGump.SetInScreen();
                chatGump.BringOnTop();
            }
        }
    }

    internal static bool OpenCorpse(World world, uint serial)
    {
        if (!SerialHelper.IsItem(serial))
        {
            return false;
        }

        Item item = world.Items.Get(serial);

        if (item == null || !item.IsCorpse || item.IsDestroyed)
        {
            return false;
        }

        world.Player.ManualOpenedCorpses.Add(serial);
        DoubleClick(world, serial);

        return true;
    }

    /// <summary>
    ///
    /// </summary>
    /// <returns>False if no backpack was opened</returns>
    internal static bool CloseBackpack(World world)
    {
        Gump g;

        Item backpack = world.Player.Backpack;

        if (backpack == null)
        {
            return false;
        }

            // Record action for script recording
            ScriptRecorder.Instance.RecordCloseContainer(backpack.Serial, "backpack");

        g = UIManager.GetGump<ContainerGump>(backpack);
        g ??= UIManager.GetGump<GridContainer>(backpack);

        if (g != null)
        {
            g.Dispose();
            return true;
        }

        return false;
    }

    internal static bool OpenBackpack(World world)
    {
        Item backpack = world.Player.Backpack;

        if (backpack == null)
        {
            return false;
        }

        Gump backpackGump = UIManager.GetGump<ContainerGump>(backpack);
        if (backpackGump == null)
        {
            backpackGump = UIManager.GetGump<GridContainer>(backpack);
            if (backpackGump == null)
            {
                DoubleClick(world, backpack);
                return true;
            }
            else
            {
                backpackGump.RequestUpdateContents();
                backpackGump.SetInScreen();
                backpackGump.BringOnTop();
            }
        }
        else
        {
            ((ContainerGump)backpackGump).IsMinimized = false;
            backpackGump.SetInScreen();
            backpackGump.BringOnTop();
        }
        return true;
    }

    private static uint _lastAttackQuery;
    internal static void Attack(World world, uint serial)
    {
        if (ProfileManager.CurrentProfile is { EnabledCriminalActionQuery:true })
        {
            Mobile m = world.Mobiles.Get(serial);

            if (m != null && (world.Player.NotorietyFlag == NotorietyFlag.Innocent || world.Player.NotorietyFlag == NotorietyFlag.Ally) && m.NotorietyFlag == NotorietyFlag.Innocent && m != world.Player)
            {
                bool shouldAdd = true;

                UIManager.ForEach<QuestionGump>(g =>
                {
                    if (g.Type == QuestionGump.QuestionType.Attack && _lastAttackQuery == serial){
                        shouldAdd = false;
                        return;
                    }

                    if (g.Type == QuestionGump.QuestionType.Attack && _lastAttackQuery != serial)
                        g.Dispose();
                });

                if (!shouldAdd)
                    return;

                _lastAttackQuery = serial;

                var messageBox = new QuestionGump
                (
                    world,
                    TazLang.Get("this_may_flag_you_criminal"),
                    s =>
                    {
                        if (s)
                        {
                            Socket.Send_AttackRequest(serial);
                        }
                    }
                ){ Type = QuestionGump.QuestionType.Attack };

                UIManager.Add(messageBox);
                return;
            }
        }

        // Record action for script recording
        ScriptRecorder.Instance.RecordAttack(serial);
        ScriptingInfoGump.AddOrUpdateInfo("Last Attacked", $"0x{serial:X8}");

        world.TargetManager.NewTargetSystemSerial = serial;
        world.TargetManager.LastAttack = serial;
        Socket.Send_AttackRequest(serial);
    }

    internal static void QueueOpenCorpse(uint serial, bool ownCorpse = false)
    {
        bool opened = false;

        ObjectActionQueue.Instance.Enqueue(
            new ObjectActionQueueItem(() =>
            {
                opened = false;

                if (serial == 0)
                    return;

                Item item = World.Instance?.Items?.Get(serial);
                if (item != null &&
                    !item.IsDestroyed &&
                    item.IsCorpse &&
                    item.Distance <= ProfileManager.CurrentProfile.AutoOpenCorpseRange
                   )
                {
                    ObjectActionQueueItem.DoubleClick(serial).Action(); // Using the 'Action' here to remain DRY.
                    opened = true;
                }
            })
            {
                // A corpse that was too far (or gone) was never opened, so don't start the shared
                // object delay; letting the queue drain to the next corpse this same tick.
                TriggersGlobalCooldown = () => opened
            },
            ownCorpse ? ActionPriority.Immediate :
                World.Instance.Player.ManualOpenedCorpses.Contains(serial) ? ActionPriority.ManualUseItem : ActionPriority.OpenCorpse
        );
    }

    internal static void DoubleClickQueued(uint serial) => ObjectActionQueue.Instance.Enqueue(ObjectActionQueueItem.DoubleClick(serial), ActionPriority.UseItem);

    internal static void DoubleClickQueued(uint serial, bool ignoreWarMode)
    {
        if (World.Instance != null)
            ObjectActionQueue.Instance.Enqueue(new ObjectActionQueueItem(() =>
            {
                DoubleClick(World.Instance, serial, ignoreWarMode, true);
            }), ActionPriority.UseItem);
    }

    internal static void DoubleClick(World world, uint serial, bool ignoreWarMode = false, bool ignoreQueue = false)
    {
        bool isItem = SerialHelper.IsItem(serial);
        bool isMobile = SerialHelper.IsMobile(serial);

        // Record action for script recording (only for items)
        if (isItem)
            ScriptRecorder.Instance.RecordUseItem(serial);

        ScriptingInfoGump.AddOrUpdateInfo("Last Object", $"0x{serial:X}");
        Entity obj = World.Instance.Get(serial);
        if (obj != null)
            ScriptingInfoGump.AddOrUpdateInfo("Last Object Graphic", $"0x{obj.Graphic:X}");

        if (serial != world.Player && isMobile && world.Player.InWarMode && !ignoreWarMode)
        {
            RequestMobileStatus(world, serial);
            Attack(world, serial);
        }
        else
        {
            if (isItem)
            {
                Gump g = UIManager.GetGump<GridContainer>(serial);
                if (g != null)
                {
                    g.SetInScreen();
                    g.BringOnTop();
                }
            }

            if (ProfileManager.CurrentProfile.QueueManualItemUses && !ignoreQueue)
                ObjectActionQueue.Instance.Enqueue(ObjectActionQueueItem.DoubleClick(serial), ActionPriority.ManualUseItem);
            else
            {
                bool intercepted = AutoUnequipActionManager.Instance?.TryInterceptDoubleClick(serial, Socket.Send_DoubleClick) ?? false;

                if (!intercepted)
                    // Run the actual send only if the interceptor yielded control back, otherwise, the auto manager would have handled the 'send' part
                    Socket.Send_DoubleClick(serial);

                // Even when manual queueing is disabled, keep the action queue timer in sync so forced-queue actions remain properly spaced.
                if (!ignoreQueue)
                    GlobalActionCooldown.BeginCooldown();
            }
        }

        if (isItem || (isMobile && (world.Mobiles.Get(serial)?.IsHuman ?? false)))
        {
            if (SerialHelper.IsMobile(serial))
            {
                world.TargetManager.NewTargetSystemSerial = serial;
            }
            world.LastObject = serial;
        }
        else
        {
            world.LastObject = 0;
        }
    }

    internal static void SingleClick(World world, uint serial)
    {
        // add  request context menu
        Socket.Send_ClickRequest(serial);

        Entity entity = world.Get(serial);

        if (entity != null)
        {
            entity.IsClicked = true;
        }
    }

    internal static void Say(string message, ushort hue = 0xFFFF, MessageType type = MessageType.Regular, byte font = 3)
    {
            // Record action for script recording (only for regular speech)
            switch (type)
            {
                case MessageType.Regular:
                    ScriptRecorder.Instance.RecordSay(message);
                    break;
                case MessageType.Emote:
                    ScriptRecorder.Instance.RecordEmoteMsg(message);
                    break;
                case MessageType.Whisper:
                    ScriptRecorder.Instance.RecordWhisperMsg(message);
                    break;
                case MessageType.Yell:
                    ScriptRecorder.Instance.RecordYellMsg(message);
                    break;
                case MessageType.Guild:
                    ScriptRecorder.Instance.RecordGuildMsg(message);
                    break;
                case MessageType.Alliance:
                    ScriptRecorder.Instance.RecordAllyMsg(message);
                    break;
                case MessageType.Party:
                    ScriptRecorder.Instance.RecordPartyMsg(message);
                    break;
            }

        if (hue == 0xFFFF)
        {
            hue = ProfileManager.CurrentProfile.SpeechHue;
        }

        // TODO: identify what means 'older client' that uses ASCIISpeechRquest [0x03]
        //
        // Fix -> #1267
        if (Client.Game.UO.Version >= ClientVersion.CV_200)
        {
            Socket.Send_UnicodeSpeechRequest(message,
                                             type,
                                             font,
                                             hue,
                                             Settings.GlobalSettings.Language);
        }
        else
        {
            Socket.Send_ASCIISpeechRequest(message, type, font, hue);
        }
    }

    /// <summary>
    /// Prints a warning message to the client/user, bypassing normal event chain processing
    /// </summary>
    /// <param name="world">The 'world' instance to use</param>
    /// <param name="message">The message to display</param>
    internal static void PrintUserWarn(World world, string message) => Print(world, message, Constants.HUE_WARN);

    internal static void Print(string message, ushort hue = 946, MessageType type = MessageType.Regular, byte font = 3, bool unicode = true) => Print(World.Instance, message, hue, type, font, unicode);

    internal static void Print(World world, string message, ushort hue = 946, MessageType type = MessageType.Regular, byte font = 3, bool unicode = true)
    {
        // World may be null if called before the world is initialized
        if (world == null)
        {
            Log.Warn($"GameActions.Print called with null world: {message}");
            return;
        }

        if (type == MessageType.ChatSystem)
        {
            world.MessageManager.HandleMessage
            (
                null,
                message,
                "Chat",
                hue,
                type,
                font,
                TextType.OBJECT,
                unicode,
                Settings.GlobalSettings.Language
            );
            return;
        }

        Print
        (
            world,
            null,
            message,
            hue,
            type,
            font,
            unicode
        );
    }

    private static void Print
    (
        World world,
        Entity entity,
        string message,
        ushort hue = 946,
        MessageType type = MessageType.Regular,
        byte font = 3,
        bool unicode = true
    )
    {
        // World may be null if called before the world is initialized
        if (world == null)
        {
            Log.Warn($"GameActions.Print called with null world: {message}");
            return;
        }

        world.MessageManager.HandleMessage
        (
            entity,
            message,
            entity != null ? entity.Name : "System",
            hue,
            type,
            font,
            entity == null ? TextType.SYSTEM : TextType.OBJECT,
            unicode,
            Settings.GlobalSettings.Language
        );
    }

    internal static void SayParty(string message, uint serial = 0)
    {
            // Record action for script recording
            ScriptRecorder.Instance.RecordPartyMsg(message);
        Socket.Send_PartyMessage(message, serial);
    }

    internal static void RequestPartyAccept(uint serial)
    {
        Socket.Send_PartyAccept(serial);

        UIManager.GetGump<PartyInviteGump>()?.Dispose();
    }

    internal static void RequestPartyRemoveMemberByTarget() => Socket.Send_PartyRemoveRequest(0x00);

    internal static void RequestPartyRemoveMember(uint serial) => Socket.Send_PartyRemoveRequest(serial);

    internal static void RequestPartyQuit(PlayerMobile player) => Socket.Send_PartyRemoveRequest(player.Serial);

    internal static void RequestPartyInviteByTarget() => Socket.Send_PartyInviteRequest();

    internal static void RequestPartyLootState(bool isLootable) => Socket.Send_PartyChangeLootTypeRequest(isLootable);

    internal static bool PickUp
    (
        World world,
        uint serial,
        int x,
        int y,
        int amount = -1,
        Point? offset = null,
        bool isGump = false,
        bool skipQueue = false
    )
    {
        if (world.Player.IsDead || Client.Game.UO.GameCursor.ItemHold.Enabled)
        {
            return false;
        }

        Item item = world.Items.Get(serial);

        if (item == null || item.IsDestroyed || item.IsMulti || item.OnGround && (item.IsLocked || item.Distance > Constants.DRAG_ITEMS_DISTANCE))
        {
            return false;
        }

        if (amount <= -1 && item.Amount > 1 && item.ItemData.IsStackable)
        {
            if (ProfileManager.CurrentProfile.HoldShiftToSplitStack == HotKeys.IsPressed(HotKeyRegistrar.SplitStackId))
            {
                SplitMenuGump gump = UIManager.GetGump<SplitMenuGump>(item);

                if (gump != null)
                {
                    return false;
                }

                gump = new SplitMenuGump(world, item, new Point(x, y))
                {
                    X = Mouse.Position.X - 80,
                    Y = Mouse.Position.Y - 40
                };

                UIManager.Add(gump);
                UIManager.AttemptDragControl(gump, true);

                return true;
            }
        }

        if (amount <= 0)
        {
            amount = item.Amount;
        }

        bool sendPickup = !ProfileManager.CurrentProfile.QueueManualItemMoves || skipQueue;

        Client.Game.UO.GameCursor.ItemHold.Clear();
        Client.Game.UO.GameCursor.ItemHold.Set(item, (ushort)amount, offset);
        Client.Game.UO.GameCursor.ItemHold.IsGumpTexture = isGump;

        if (sendPickup && Socket.Send_PickUpRequest(item, (ushort)amount))
        {
            Client.Game.UO.GameCursor.ItemHold.PickupSent = true;
            PendingItemMoveTracker.Instance.RecordPickup(item.Serial, ItemMoveSource.Capture(item));

            // Even when manual queueing is disabled, keep the action queue timer in sync so forced-queue actions remain properly spaced.
            if (!skipQueue)
                GlobalActionCooldown.BeginCooldown();
        }

        ScriptingInfoGump.AddOrUpdateInfo("Last Picked Up Item", $"0x{item.Serial:X}");
        ScriptingInfoGump.AddOrUpdateInfo("Last Object Graphic", $"0x{item.Graphic:X}");

        if (item.OnGround)
        {
            item.RemoveFromTile();
        }

        item.TextContainer?.Clear();

        world.ObjectToRemove = item.Serial;

        return true;
    }

    internal static void DropItem(uint serial, int x, int y, int z, uint container, bool force = false)
    {
        ItemHold itemHold = Client.Game.UO.GameCursor.ItemHold;

        if (force || (itemHold.Enabled && !itemHold.IsFixedPosition && (itemHold.Serial != container || itemHold.ItemData.IsStackable)))
        {
            bool wasHeld = itemHold.Enabled && itemHold.Serial == serial;
            bool pickupSent = wasHeld && itemHold.PickupSent;
            ItemMoveSource? snapshot = wasHeld ? itemHold.ToMoveSource() : null;

            // Record action for script recording
            uint sourceSerial = wasHeld ? itemHold.Serial : serial;
            int amount = wasHeld ? itemHold.Amount : -1;
            ScriptRecorder.Instance.RecordDragDrop(sourceSerial, container, amount, x, y);

            if (ProfileManager.CurrentProfile.QueueManualItemMoves && !force && wasHeld && !pickupSent)
            {
                itemHold.Clear();
                ObjectActionQueue.Instance.Enqueue(
                    new MoveRequest(serial, container, (ushort)amount, x, y, z, source: snapshot).ToObjectActionQueueItem(),
                    ActionPriority.ManualMoveItem
                );
                return;
            }

            // A queued pickup can be held locally without ever reaching the server; lift it before
            // dropping so the server actually releases the cursor item.
            if (wasHeld && !pickupSent)
            {
                pickupSent = Socket.Send_PickUpRequest(serial, (ushort)(amount > 0 ? amount : 1));

                if (pickupSent)
                {
                    itemHold.PickupSent = true;
                    PendingItemMoveTracker.Instance.RecordPickup(serial, snapshot);
                }
            }

            bool dropSent = SendDropPacket(serial, x, y, z, container);

            if (dropSent)
            {
                // Only mirror the drop onto the hold when we were actually holding the item. Forced
                // drops sent by the move queue never populate ItemHold, and marking a stale hold as
                // dropped would make the deny handler treat unrelated rejections as manual moves.
                if (wasHeld)
                {
                    itemHold.Enabled = false;
                    itemHold.Dropped = true;
                }

                PendingItemMoveTracker.Instance.RecordStage(serial, snapshot, PendingMoveStage.Drop);
            }

            // Even when manual queueing is disabled, keep the action queue timer in sync so forced-queue actions remain properly spaced.
            // 'force' drops come from the queue itself (MoveRequest.Execute), which already manages the cooldown.
            if (!force && dropSent)
                GlobalActionCooldown.BeginCooldown();
        }
    }

    internal static bool SendDropPacket(uint serial, int x, int y, int z, uint container)
    {
        if (Client.Game.UO.Version >= ClientVersion.CV_6017)
        {
            return Socket.Send_DropRequest(
                serial,
                (ushort)x,
                (ushort)y,
                (sbyte)z,
                0,
                container
            );
        }

        return Socket.Send_DropRequest_Old(
            serial,
            (ushort)x,
            (ushort)y,
            (sbyte)z,
            container
        );
    }

    /// <summary>
    /// Release an item the server still believes is held on the cursor when the client has no active
    /// hold, dropping it into the player's backpack.
    /// </summary>
    /// <param name="serial">Last known held serial; servers generally drop their held item regardless of this field.</param>
    /// <param name="backpack">Backpack serial to receive the recovered item.</param>
    internal static void RecoverStuckCursorItem(uint serial, uint backpack)
    {
        if (SendDropPacket(serial, 0xFFFF, 0xFFFF, 0, backpack))
            PendingItemMoveTracker.Instance.RecordRecoveryDrop(serial);
    }

    internal static void Equip(World world, uint container = 0)
    {
        ItemHold itemHold = Client.Game.UO.GameCursor.ItemHold;

        if (itemHold.Enabled && !itemHold.IsFixedPosition && itemHold.ItemData.IsWearable)
        {
            if (!SerialHelper.IsValid(container))
            {
                container = world.Player.Serial;
            }

            // Record action for script recording
            ScriptRecorder.Instance.RecordEquipItem(itemHold.Serial, (Layer)itemHold.ItemData.Layer);

            ItemMoveSource snapshot = itemHold.ToMoveSource();
            bool pickupSent = itemHold.PickupSent;

            if (!pickupSent)
            {
                pickupSent = Socket.Send_PickUpRequest(itemHold.Serial, itemHold.Amount);

                if (pickupSent)
                {
                    itemHold.PickupSent = true;
                    PendingItemMoveTracker.Instance.RecordPickup(itemHold.Serial, snapshot);
                }
            }

            if (Socket.Send_EquipRequest(itemHold.Serial, (Layer)itemHold.ItemData.Layer, container))
            {
                PendingItemMoveTracker.Instance.RecordStage(itemHold.Serial, snapshot, PendingMoveStage.Equip);
                itemHold.Enabled = false;
                itemHold.Dropped = true;

                // Even when manual queueing is disabled, keep the action queue timer in sync so forced-queue actions remain properly spaced.
                GlobalActionCooldown.BeginCooldown();
            }
        }
    }

    /// <summary>
    /// Queues unequipping the item occupying <paramref name="layer"/> to the player's backpack, then
    /// equipping the currently held item into that layer on <paramref name="container"/>. Used by the
    /// paperdolls when a wearable is dropped onto an already-occupied layer.
    /// </summary>
    internal static void QueueEquipSwap(World world, uint container, Layer layer, uint existingSerial)
    {
        Item backpack = world.Player?.Backpack;
        ItemHold itemHold = Client.Game.UO.GameCursor.ItemHold;
        uint heldSerial = itemHold.Serial;

        // Can't make room without somewhere to put the existing item.
        if (backpack == null)
            return;

        bool localOnlyHold = ProfileManager.CurrentProfile.QueueManualItemMoves && !itemHold.PickupSent;
        ItemMoveSource? equipSource = localOnlyHold ? itemHold.ToMoveSource() : null;

        // With manual moves off the held item already sits on the server's cursor, which would make
        // the queued unequip's pickup fail. Drop it into the backpack to free the cursor; the queued
        // equip then picks it back up. With manual moves on and no server pickup, the pickup is
        // deferred to the queue, so there is no server cursor to clear.
        if (localOnlyHold)
            itemHold.Clear();
        else
            DropItem(heldSerial, 0xFFFF, 0xFFFF, 0, backpack.Serial);

        // The KR equip macro equips items the server already holds in a container, so it can only run
        // once the held item has been dropped into the backpack above. It replaces whatever occupies
        // the target layer server-side, so no separate unequip request is needed.
        if (ProfileManager.ServerSettings?.UseKrEquipSwap == true)
        {
            Socket.Send_EquipMacroKR(stackalloc uint[] { heldSerial });
            return;
        }

        if (existingSerial != 0)
            ObjectActionQueue.Instance.Enqueue(
                new MoveRequest(existingSerial, backpack.Serial).ToObjectActionQueueItem(),
                ActionPriority.UnequipItem
            );

        ObjectActionQueue.Instance.Enqueue(
            new MoveRequest(heldSerial, container, layer: layer, moveType: MoveType.Equip, source: equipSource).ToObjectActionQueueItem(),
            ActionPriority.EquipItem
        );
    }

    internal static bool ReplyGump(World world, uint local, uint server, int button, uint[] switches = null, Tuple<ushort, string>[] entries = null)
    {
        if (!NetClientExt.GumpResponseFits(switches, entries))
        {
            Print(world, TazLang.Get("gump_response_too_long", "Response too long. Shorten the text before submitting."));
            return false;
        }

        ScriptRecorder.Instance.RecordReplyGump(server, button, switches, entries);
        ScriptingInfoGump.AddOrUpdateInfo("Last Gump Button", button);

        if (switches != null)
            ScriptingInfoGump.AddOrUpdateInfo("Last Gump Switch", string.Join(", ", switches));

        if (entries != null)
            ScriptingInfoGump.AddOrUpdateInfo("Last Gump Entries", string.Join(", ", entries));


        bool sent = Socket.Send_GumpResponse(world, local,
                                             server,
                                             button,
                                             switches,
                                             entries);
        if (CUOEnviroment.Debug && sent)
            Print(world, $"Gump Button: {button} for gump: {server}");
        return sent;
    }

    internal static void RequestHelp() => Socket.Send_HelpRequest();

    internal static void RequestQuestMenu(World world) => Socket.Send_QuestMenuRequest(world);

    internal static void RequestProfile(uint serial) => Socket.Send_ProfileRequest(serial);

    internal static void ChangeSkillLockStatus(ushort skillindex, byte lockstate) => Socket.Send_SkillStatusChangeRequest(skillindex, lockstate);

    internal static void RequestMobileStatus(World world, uint serial, bool force = false)
    {
        if (world.InGame)
        {
            Entity ent = world.Get(serial);

            if (ent != null)
            {
                if (force)
                {
                    if (ent.HitsRequest >= HitsRequestStatus.Pending)
                    {
                        SendCloseStatus(world, serial);
                    }
                }

                if (ent.HitsRequest < HitsRequestStatus.Received)
                {
                    ent.HitsRequest = HitsRequestStatus.Pending;
                    force = true;
                }
            }

            if (force && SerialHelper.IsValid(serial))
            {
                //ent = ent ?? World.Player;
                //ent.AddMessage(MessageType.Regular, $"PACKET SENT: 0x{serial:X8}", 3, 0x34, true, TextType.OBJECT);
                Socket.Send_StatusRequest(serial);
            }
        }
    }

    internal static void SendCloseStatus(World world, uint serial, bool force = false)
    {
        if (Client.Game.UO.Version >= ClientVersion.CV_200 && world.InGame)
        {
            Entity ent = world.Get(serial);

            if (ent != null && ent.HitsRequest >= HitsRequestStatus.Pending)
            {
                ent.HitsRequest = HitsRequestStatus.None;
                force = true;
            }

            if (force && SerialHelper.IsValid(serial))
            {
                //ent = ent ?? World.Player;
                //ent.AddMessage(MessageType.Regular, $"PACKET REMOVED SENT: 0x{serial:X8}", 3, 0x34 + 10, true, TextType.OBJECT);
                Socket.Send_CloseStatusBarGump(serial);
            }
        }
    }

    internal static void CastSpellFromBook(int index, uint bookSerial)
    {
        if (index >= 0)
        {
            LastSpellIndex = index;
            SpellVisualRangeManager.Instance.ClearCasting();
            Socket.Send_CastSpellFromBook(index, bookSerial);
            SpellVisualRangeManager.Instance.BeginCastingFromClient(index);
        }
    }

    internal static void QuickHeal(World world, uint target) =>
        QuickAction(world, target, ProfileManager.CurrentProfile.QuickHealAction);

    internal static void QuickCure(World world, uint target) =>
        QuickAction(world, target, ProfileManager.CurrentProfile.QuickCureAction);

    /// <summary>
    /// Performs the configured quick heal/cure <paramref name="action"/> on <paramref name="target"/>.
    /// Bandages are applied via <see cref="UseBandageOnTarget"/>; spells are cast and the target is
    /// auto-selected once the server sends the target cursor (see the party heal timer consumed by the
    /// target cursor handler).
    /// </summary>
    internal static void QuickAction(World world, uint target, HealthBarQuickAction action)
    {
        if (action == HealthBarQuickAction.Bandage)
        {
            UseBandageOnTarget(world, target);

            return;
        }

        CastSpell(action.GetSpellId());
        world.Party.PartyHealTimer = Time.Ticks + 50;
        world.Party.PartyHealTarget = target;
    }

    /// <summary>
    /// Applies a bandage to <paramref name="target"/> using the same server-compatibility path as the
    /// bandage agent: servers that support the target-object packet get a single packet, while older
    /// servers require double-clicking the bandage and then auto-targeting. The bandage graphic and
    /// target type come from the bandage agent profile settings.
    /// </summary>
    /// <returns><see langword="false"/> when no bandage matching the configured graphic is available.</returns>
    internal static bool UseBandageOnTarget(World world, uint target)
    {
        Profile profile = ProfileManager.CurrentProfile;
        ushort graphic = profile?.BandageAgentGraphic ?? 0x0E21;

        Item bandage = world.Player?.FindItemByGraphic(graphic) ?? world.Player?.FindBandage(graphic);

        if (bandage == null)
            return false;

        if (profile?.BandageAgentUseNewPacket ?? true)
            Socket.Send_TargetSelectedObject(bandage.Serial, target);
        else
        {
            TargetManager.SetAutoTarget(target, profile?.BandageAgentTargetType ?? TargetType.Beneficial);
            DoubleClick(world, bandage.Serial);
        }

        return true;
    }

    internal static void CastSpell(int index)
    {
        if (index >= 0)
        {
            // Check if auto unequip manager wants to intercept
            if (AutoUnequipActionManager.Instance?.TryInterceptSpellCast(index) ?? false)
            {
                return; // Manager will handle the cast via queue
            }

            CastSpellDirect(index);
        }
    }

    internal static void CastSpellDirect(int index)
    {
        if (index >= 0)
        {
            LastSpellIndex = index;
            SpellVisualRangeManager.Instance.ClearCasting();
            Socket.Send_CastSpell(index);
            SpellVisualRangeManager.Instance.BeginCastingFromClient(index);

            // Record action for script recording
            string name = SpellDefinition.FullIndexGetSpell(index).Name;
            ScriptRecorder.Instance.RecordCastSpell(name);
            ScriptingInfoGump.AddOrUpdateInfo("Last Spell", name);
        }
    }

    /// <summary>
    ///
    /// </summary>
    /// <param name="name">Can be a partial match</param>
    internal static bool CastSpellByName(string name, bool partialMatch = true)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;

        name = name.Trim();

        if (SpellDefinition.TryGetSpellFromName(name, out SpellDefinition spellDef, partialMatch))
        {
            // Record action for script recording
            ScriptRecorder.Instance.RecordCastSpell(name);
            ScriptingInfoGump.AddOrUpdateInfo("Last Spell", name);

            CastSpell(spellDef.ID);
            return true;
        }

        return false;
    }

    internal static void OpenGuildGump(World world) => Socket.Send_GuildMenuRequest(world);

    internal static void ChangeStatLock(byte stat, Lock state) => Socket.Send_StatLockStateRequest(stat, state);

    internal static void Rename(uint serial, string name) => Socket.Send_RenameRequest(serial, name);

    public static void Logout(World world)
    {
        if (world == null)
            return;

        // Logout can be a request the server answers later, leaving the game scene (and therefore the
        // macro tick) alive for a while. Stop here instead of letting a macro keep firing actions while
        // the character is on its way out.
        world.Macros.StopExecution();

        // The player or profile can already be gone when the confirmation is answered during
        // teardown (or a script calls this from outside the game); skip the snapshot then.
        if (world.Player != null && ProfileManager.CurrentProfile != null)
        {
            LastEquipmentManager.Save(
                world.Player.GetEquippedItems(),
                ProfileManager.CurrentProfile.ServerName,
                world.Player.Name,
                ProfileManager.CurrentProfile.Username,
                world.Player.Graphic,
                world.Player.Hue,
                world.Player.IsFemale
            );
        }

        LoginHandshake.Reconnect = false;
        WorldMapGump.ClearMapCache();

        GameScene scene = Client.Game.GetScene<GameScene>();

        if (scene == null)
            return;

        scene.DisconnectionRequested = true;

        if ((world.ClientFeatures.Flags & CharacterListFlags.CLF_OWERWRITE_CONFIGURATION_BUTTON) != 0)
        {
            Socket?.Send_LogoutNotification();
        }
        else
        {
            Client.Game.SetScene(new LoginScene(world));

            Socket?.Disconnect();
            Socket = new AsyncNetClient();
        }
    }

    internal static void UseSkill(int index)
    {
        if (index >= 0)
        {
                // Record action for script recording
                string skillName = "";
                if (index < World.Instance.Player.Skills.Length)
                    skillName = World.Instance.Player.Skills[index].Name;
                ScriptRecorder.Instance.RecordUseSkill(skillName);
                ScriptingInfoGump.AddOrUpdateInfo("Last Skill", skillName);

            LastSkillIndex = index;
            Socket.Send_UseSkill(index);
        }
    }

    internal static void OpenPopupMenu(uint serial, bool shift = false)
    {
        shift = shift || Keyboard.Shift;

        if (ProfileManager.CurrentProfile.HoldShiftForContext && !shift)
        {
            return;
        }

        Socket.Send_RequestPopupMenu(serial);
    }

    internal static void ResponsePopupMenu(uint serial, ushort index)
    {
        // Record action for script recording
        ScriptRecorder.Instance.RecordContextMenu(serial, index);
        ScriptingInfoGump.AddOrUpdateInfo("Last Context Menu response", index);

        Socket.Send_PopupMenuSelection(serial, index);
    }

    internal static void MessageOverhead(World world, string message, uint entity) => Print(world, world.Get(entity), message);

    internal static void MessageOverhead(World world, string message, ushort hue, uint entity) => Print(world, world.Get(entity), message, hue);

    internal static void AcceptTrade(uint serial, bool accepted) => Socket.Send_TradeResponse(serial, 2, accepted);

    internal static void CancelTrade(uint serial) => Socket.Send_TradeResponse(serial, 1, false);

    internal static void AllNames(World world)
    {
        foreach (Mobile mobile in world.Mobiles.Values)
        {
            if (mobile != world.Player)
            {
                Socket.Send_ClickRequest(mobile.Serial);
            }
        }

        foreach (Item item in world.Items.Values)
        {
            if (item.IsCorpse)
            {
                Socket.Send_ClickRequest(item.Serial);
            }
        }
    }

    internal static void OpenDoor() => Socket.Send_OpenDoor();

    internal static void EmoteAction(string action) => Socket.Send_EmoteAction(action);

    internal static void OpenAbilitiesBook(World world)
    {
        if (UIManager.GetGump<CombatBookGump>() == null)
        {
            UIManager.Add(new CombatBookGump(world, 100, 100));
        }
    }



    private static void SendAbility(World world, byte idx, bool primary)
    {
        if ((world.ClientLockedFeatures.Flags & LockedFeatureFlags.AOS) == 0)
        {
            if (primary)
                Socket.Send_StunRequest();
            else
                Socket.Send_DisarmRequest();
        }
        else
        {
            Socket.Send_UseCombatAbility(world, idx);
        }
    }

    internal static void UsePrimaryAbility(World world)
    {
        ref Ability ability = ref world.Player.Abilities[0];

        if (((byte)ability & 0x80) == 0)
        {
            for (int i = 0; i < 2; i++)
            {
                world.Player.Abilities[i] &= (Ability)0x7F;
            }

            SendAbility(world, (byte)ability, true);
        }
        else
        {
            SendAbility(world, 0, true);
        }

        ScriptRecorder.Instance.RecordAbility("primary");

        ability ^= (Ability)0x80;
    }

    internal static void UseSecondaryAbility(World world)
    {
        ref Ability ability = ref world.Player.Abilities[1];

        if (((byte)ability & 0x80) == 0)
        {
            for (int i = 0; i < 2; i++)
            {
                world.Player.Abilities[i] &= (Ability)0x7F;
            }

            SendAbility(world, (byte)ability, false);
        }
        else
        {
            SendAbility(world, 0, true);
        }

        ScriptRecorder.Instance.RecordAbility("secondary");

        ability ^= (Ability)0x80;
    }

    // ===================================================
    [Obsolete("temporary workaround to not break assistants")]
    public static void UsePrimaryAbility() => UsePrimaryAbility(Client.Game.UO.World);

    [Obsolete("temporary workaround to not break assistants")]
    public static void UseSecondaryAbility() => UseSecondaryAbility(Client.Game.UO.World);
    // ===================================================

    internal static void QuestArrow(bool rightClick) => Socket.Send_ClickQuestArrow(rightClick);

    internal static void GrabItem(World world, uint serial, ushort amount, uint bag = 0, bool stack = true)
    {
        //Socket.Send(new PPickUpRequest(serial, amount));

        Item backpack = world.Player.Backpack;

        if (backpack == null)
            return;

        if (bag == 0)
            bag = ProfileManager.CurrentProfile.GrabBagSerial == 0 ? backpack.Serial : ProfileManager.CurrentProfile.GrabBagSerial;

        if (!world.Items.Contains(bag))
        {
            Print(world, TazLang.Get("grab_bag_not_found"));
            ProfileManager.CurrentProfile.GrabBagSerial = 0;
            bag = backpack.Serial;
        }

        PickUp(world, serial, 0, 0, amount);

        if (stack)
            DropItem
            (
                serial,
                0xFFFF,
                0xFFFF,
                0,
                bag
            );
        else
            DropItem
            (
                serial,
                0,
                0,
                0,
                bag
            );
    }

    public static void RequestEquippedOPL(World world) => RequestEquippedOPL(world, world.Player);

    /// <summary>
    ///     Requests the tooltip property lists of every item a mobile has equipped, so information
    ///     derived from them (such as equipment durability) can be tracked for that mobile.
    /// </summary>
    /// <param name="world">The active world.</param>
    /// <param name="mobile">The mobile whose equipment should be requested. No-op when <see langword="null" />.</param>
    public static void RequestEquippedOPL(World world, Mobile mobile)
    {
        if (mobile == null)
            return;

        foreach (Layer layer in Enum.GetValues(typeof(Layer)))
        {
            Item item = mobile.FindItemByLayer(layer);
            if(item == null) continue;

            world.OPL.Contains(item); //Requests data if we don't have it
        }
    }

    /// <summary>
    ///     Double-clicks the player's saved mount to mount up. The saved mount may be a creature or
    ///     a mount item on some servers, including one held in a container.
    /// </summary>
    /// <param name="useQueue">
    ///     If <see langword="true" />, routes through <see cref="DoubleClickQueued(uint, bool)" />.
    ///     If <see langword="false" />, sends the double-click immediately, bypassing <see cref="ObjectActionQueue" />.
    /// </param>
    /// <returns>The outcome of the attempt.</returns>
    internal static MountResult Mount(bool useQueue = true)
    {
        if (World.Instance == null)
            return MountResult.NoWorld;

        Profile profile = ProfileManager.CurrentProfile;
        if (profile == null)
            return MountResult.NoWorld; // Honestly, should never happen.

        if (profile.SavedMountSerial == 0)
            return MountResult.NoDesignatedMount;

        Entity mount = World.Instance.Get(profile.SavedMountSerial);
        if (mount == null)
            return MountResult.MountNotFound;

        // Items held in a container use container-relative coordinates, so their Distance is
        // meaningless. They are always reachable by double-click.
        bool isContainedItem = mount is Item { OnGround: false };

        if (!isContainedItem && mount.Distance > profile.MountDistance)
            return MountResult.MountTooFar;

        if (useQueue)
            DoubleClickQueued(profile.SavedMountSerial, true);
        else
            DoubleClick(World.Instance, profile.SavedMountSerial, true, true);

        ScriptRecorder.Instance.RecordMount(mount);
        return MountResult.Success;
    }

    /// <summary>Outcome of a <see cref="Mount(bool)" /> attempt.</summary>
    internal enum MountResult
    {
        NoWorld,
        Success,
        NoDesignatedMount,
        MountNotFound,
        MountTooFar
    }
}
