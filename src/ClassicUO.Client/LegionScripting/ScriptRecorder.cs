using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ClassicUO.Game.Data;

namespace ClassicUO.LegionScripting
{
    /// <summary>
    /// Records user actions and generates Python script code
    /// </summary>
    public class ScriptRecorder
    {
        private static ScriptRecorder _instance;
        private static readonly object _lock = new object();

        public static ScriptRecorder Instance
        {
            get
            {
                if (_instance == null)
                {
                    lock (_lock)
                    {
                        if (_instance == null)
                            _instance = new ScriptRecorder();
                    }
                }
                return _instance;
            }
        }

        private readonly List<RecordedAction> _recordedActions = new List<RecordedAction>();
        private readonly object _actionsLock = new object();
        private bool _isRecording = false;
        private bool _isPaused = false;
        private uint _startTime = 0;
        private uint _lastActionTime = 0;
        private int _lastPlayerX = -1;
        private int _lastPlayerY = -1;

        public bool IsRecording => _isRecording;
        public bool IsPaused => _isPaused;
        public int ActionCount
        {
            get
            {
                lock (_actionsLock)
                {
                    return _recordedActions.Count;
                }
            }
        }

        public uint RecordingDuration => _isRecording ? (Time.Ticks - _startTime) : 0;

        public event EventHandler RecordingStateChanged;
        public event EventHandler<RecordedAction> ActionRecorded;

        private ScriptRecorder() { }

        public void StartRecording()
        {
            lock (_actionsLock)
            {
                _isRecording = true;
                _isPaused = false;
                _startTime = Time.Ticks;
                _lastActionTime = _startTime;
                _lastPlayerX = -1;
                _lastPlayerY = -1;
                _recordedActions.Clear();
            }
            RecordingStateChanged?.Invoke(this, EventArgs.Empty);
        }

        public void StopRecording()
        {
            lock (_actionsLock)
            {
                _isRecording = false;
                _isPaused = false;
            }
            RecordingStateChanged?.Invoke(this, EventArgs.Empty);
        }

        public void PauseRecording()
        {
            if (_isRecording)
            {
                _isPaused = true;
                RecordingStateChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public void ResumeRecording()
        {
            if (_isRecording && _isPaused)
            {
                _isPaused = false;
                _lastActionTime = Time.Ticks; // Reset timing for next action
                RecordingStateChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public void ClearRecording()
        {
            lock (_actionsLock)
            {
                _recordedActions.Clear();
            }
        }

        public void RecordAction(string actionType, Dictionary<string, object> parameters)
        {
            if (!_isRecording || _isPaused)
                return;

            uint currentTime = Time.Ticks;
            uint delayFromPrevious = currentTime - _lastActionTime;

            var action = new RecordedAction(actionType, parameters, currentTime, delayFromPrevious);

            lock (_actionsLock)
            {
                _recordedActions.Add(action);
            }

            _lastActionTime = currentTime;
            ActionRecorded?.Invoke(this, action);
        }

        // Specific recording methods for common actions
        public void RecordWalk(Direction direction) => RecordAction("walk", new Dictionary<string, object> { { "direction", direction } });

        public void RecordRun(Direction direction) => RecordAction("run", new Dictionary<string, object> { { "direction", direction } });

        public void RecordUseItem(uint serial) => RecordAction("useitem", new Dictionary<string, object> { { "serial", serial } });

        public void RecordCastSpell(string spellName) => RecordAction("cast", new Dictionary<string, object> { { "spell", spellName } });

        public void RecordSay(string message) => RecordAction("say", new Dictionary<string, object> { { "message", message } });

        public void RecordDragDrop(uint itemSerial, uint toSerial, int amount = -1, int x = -1, int y = -1)
        {
            var parameters = new Dictionary<string, object>
            {
                { "from", itemSerial },
                { "to", toSerial }
            };

            if (amount > 0) parameters["amount"] = amount;
            if (x >= 0) parameters["x"] = x;
            if (y >= 0) parameters["y"] = y;

            RecordAction("dragdrop", parameters);
        }

        public void RecordTarget(uint serial) => RecordAction("target", new Dictionary<string, object> { { "serial", serial } });

        public void RecordTargetLocation(ushort x, ushort y, short z, ushort graphic = 0)
        {
            var parameters = new Dictionary<string, object>
            {
                { "x", x },
                { "y", y },
                { "z", z }
            };

            if (graphic > 0) parameters["graphic"] = graphic;

            RecordAction("targetlocation", parameters);
        }

        public void RecordCloseContainer(uint serial, string containerType = "container") => RecordAction("closecontainer", new Dictionary<string, object>
            {
                { "serial", serial },
                { "type", containerType }
            });

        /// <summary>
        /// Records a walk/run when the player's tile actually changes. Direction is derived
        /// from the position delta because the completed step is already dequeued by the time
        /// the player's position-change notification fires, so the step queue can't be trusted.
        /// </summary>
        public void UpdatePlayerPosition(int x, int y, bool isRunning)
        {
            if (!_isRecording || _isPaused)
                return;

            bool moved = _lastPlayerX != -1 && _lastPlayerY != -1 &&
                (_lastPlayerX != x || _lastPlayerY != y);

            if (moved)
            {
                int deltaX = Math.Abs(x - _lastPlayerX);
                int deltaY = Math.Abs(y - _lastPlayerY);

                // A single UO step changes at most one tile per axis. Larger jumps are
                // teleports/resyncs and must not be replayed as movement.
                if (Math.Max(deltaX, deltaY) == 1)
                {
                    Direction direction = DirectionHelper.CalculateDirection(_lastPlayerX, _lastPlayerY, x, y);

                    if (isRunning)
                        RecordRun(direction);
                    else
                        RecordWalk(direction);
                }
            }

            _lastPlayerX = x;
            _lastPlayerY = y;
        }

        public void RecordAttack(uint serial) => RecordAction("attack", new Dictionary<string, object> { { "serial", serial } });

        public void RecordBandageSelf() => RecordAction("bandageself", new Dictionary<string, object>());

        public void RecordContextMenu(uint serial, ushort index) => RecordAction("contextmenu", new Dictionary<string, object>
            {
                { "serial", serial },
                { "index", index }
            });

        public void RecordMenuResponse(uint serial, ushort menuId, int index, ushort itemGraphic, ushort itemHue)
        {
            var parameters = new Dictionary<string, object>
            {
                { "serial", serial },
                { "menuid", menuId },
                { "index", index }
            };

            if (itemGraphic != 0)
                parameters["itemgraphic"] = itemGraphic;

            if (itemHue != 0)
                parameters["itemhue"] = itemHue;

            RecordAction("menuresponse", parameters);
        }

        public void RecordGrayMenuResponse(uint serial, ushort menuId, ushort index)
        {
            var parameters = new Dictionary<string, object>
            {
                { "serial", serial },
                { "menuid", menuId },
                { "index", index }
            };

            RecordAction("graymenuresponse", parameters);
        }

        public void RecordUseSkill(string skillName) => RecordAction("useskill", new Dictionary<string, object> { { "skill", skillName } });

        public void RecordEquipItem(uint serial, Layer layer) => RecordAction("equipitem", new Dictionary<string, object>
            {
                { "serial", serial },
                { "layer", layer.ToString() }
            });

        public void RecordReplyGump(uint gumpId, int button, uint[] switches = null, Tuple<ushort, string>[] entries = null)
        {
            var parameters = new Dictionary<string, object>
            {
                { "gumpid", gumpId },
                { "button", button }
            };

            if (switches != null && switches.Length > 0)
                parameters["switches"] = string.Join(",", switches);

            if (entries != null && entries.Length > 0)
                parameters["entries"] = entries;

            RecordAction("replygump", parameters);
        }

        public void RecordPartyMsg(string message) => RecordAction("partymsg", new Dictionary<string, object> { { "message", message } });

        public void RecordGuildMsg(string message) => RecordAction("guildmsg", new Dictionary<string, object> { { "message", message } });

        public void RecordAllyMsg(string message) => RecordAction("allymsg", new Dictionary<string, object> { { "message", message } });

        public void RecordWhisperMsg(string message) => RecordAction("whispermsg", new Dictionary<string, object> { { "message", message } });

        public void RecordYellMsg(string message) => RecordAction("yellmsg", new Dictionary<string, object> { { "message", message } });

        public void RecordEmoteMsg(string message) => RecordAction("emotemsg", new Dictionary<string, object> { { "message", message } });

        public void RecordMount(uint serial) => RecordAction("mount", new Dictionary<string, object> { { "serial", serial } });

        public void RecordDismount() => RecordAction("dismount", new Dictionary<string, object>());

        public void RecordAbility(string ability) => RecordAction("ability", new Dictionary<string, object> { { "ability", ability } });

        public void RecordVirtue(string virtue) => RecordAction("virtue", new Dictionary<string, object> { { "virtue", virtue } });

        public void RecordWaitForGump(uint gumpid) => RecordAction("waitforgump", new Dictionary<string, object> { { "id", gumpid } });

        public List<RecordedAction> GetRecordedActions()
        {
            lock (_actionsLock)
            {
                return new List<RecordedAction>(_recordedActions);
            }
        }

        public void RemoveActionAt(int index)
        {
            lock (_actionsLock)
            {
                if (index >= 0 && index < _recordedActions.Count)
                {
                    _recordedActions.RemoveAt(index);
                }
            }
        }

        public void SwapActions(int index1, int index2)
        {
            lock (_actionsLock)
            {
                if (index1 >= 0 && index1 < _recordedActions.Count &&
                    index2 >= 0 && index2 < _recordedActions.Count &&
                    index1 != index2)
                {
                    RecordedAction temp = _recordedActions[index1];
                    _recordedActions[index1] = _recordedActions[index2];
                    _recordedActions[index2] = temp;
                }
            }
        }

        private static string QuotePythonString(string value)
        {
            var result = new StringBuilder(value.Length + 2);
            result.Append('"');
            foreach (char c in value)
            {
                switch (c)
                {
                    case '\\': result.Append("\\\\"); break;
                    case '"': result.Append("\\\""); break;
                    case '\n': result.Append("\\n"); break;
                    case '\r': result.Append("\\r"); break;
                    case '\t': result.Append("\\t"); break;
                    default:
                        if (char.IsControl(c))
                            result.Append($"\\u{(int)c:X4}");
                        else
                            result.Append(c);
                        break;
                }
            }
            result.Append('"');
            return result.ToString();
        }

        public string GenerateScript(bool includePauses = true)
        {
            List<RecordedAction> actions;
            lock (_actionsLock)
            {
                actions = new List<RecordedAction>(_recordedActions);
            }

            if (actions.Count == 0)
                return "# No actions recorded";

            var script = new StringBuilder();
            script.AppendLine("# Generated Legion Py Script");
            script.AppendLine("# Created: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            script.AppendLine();
            script.AppendLine("import API");
            script.AppendLine();

            bool firstAction = true;
            foreach (RecordedAction action in actions)
            {
                // Add timing delay (skip for first action)
                if (includePauses && !firstAction && action.DelayFromPrevious > 100) // Only add delays > 100ms
                {
                    double delaySeconds = action.DelayFromPrevious / 1000.0;
                    script.AppendLine($"API.Pause({delaySeconds:F2})");
                }
                firstAction = false;

                // Generate API call based on action type
                switch (action.ActionType.ToLower())
                {
                    case "walk":
                        if (action.Parameters.TryGetValue("direction", out object walkDir))
                            script.AppendLine($"API.Walk(\"{Utility.GetDirectionString((Direction)walkDir)}\")");
                        break;

                    case "run":
                        if (action.Parameters.TryGetValue("direction", out object runDir))
                            script.AppendLine($"API.Run(\"{Utility.GetDirectionString((Direction)runDir)}\")");
                        break;

                    case "useitem":
                        if (action.Parameters.TryGetValue("serial", out object serial))
                            script.AppendLine($"API.UseObject(0x{serial:X8})");
                        break;

                    case "cast":
                        if (action.Parameters.TryGetValue("spell", out object spell))
                            script.AppendLine($"API.CastSpell(\"{spell}\")");
                        break;

                    case "dragdrop":
                        if (action.Parameters.TryGetValue("from", out object from) &&
                            action.Parameters.TryGetValue("to", out object to))
                        {
                            string dragDropCall = $"API.MoveItem(0x{from:X8}, 0x{to:X8}";

                            if (action.Parameters.TryGetValue("amount", out object amount))
                                dragDropCall += $", {amount}";
                            else
                                dragDropCall += ", -1";

                            if (action.Parameters.TryGetValue("x", out object x) &&
                                action.Parameters.TryGetValue("y", out object y))
                                dragDropCall += $", {x}, {y}";

                            dragDropCall += ")";
                            script.AppendLine(dragDropCall);
                        }
                        break;

                    case "target":
                        if (action.Parameters.TryGetValue("serial", out object targetSerial))
                            script.AppendLine($"API.Target(0x{targetSerial:X8})");
                        break;

                    case "targetlocation":
                        if (action.Parameters.TryGetValue("x", out object targX) &&
                            action.Parameters.TryGetValue("y", out object targY) &&
                            action.Parameters.TryGetValue("z", out object targZ))
                        {
                            if (action.Parameters.TryGetValue("graphic", out object graphic))
                                script.AppendLine($"API.Target({targX}, {targY}, {targZ}, 0x{graphic:X4})");
                            else
                                script.AppendLine($"API.Target({targX}, {targY}, {targZ})");
                        }
                        break;

                    case "attack":
                        if (action.Parameters.TryGetValue("serial", out object attackSerial))
                            script.AppendLine($"API.Attack(0x{attackSerial:X8})");
                        break;

                    case "bandageself":
                        script.AppendLine("API.BandageSelf()");
                        break;

                    case "contextmenu":
                        if (action.Parameters.TryGetValue("serial", out object contextSerial) &&
                            action.Parameters.TryGetValue("index", out object contextIndex))
                            script.AppendLine($"API.ContextMenu(0x{contextSerial:X8}, {contextIndex})");
                        break;

                    case "menuresponse":
                        if (action.Parameters.TryGetValue("serial", out object menuSerial) &&
                            action.Parameters.TryGetValue("menuid", out object menuId) &&
                            action.Parameters.TryGetValue("index", out object menuIndex))
                        {
                            int indexValue = Convert.ToInt32(menuIndex);

                            string menuCall = $"API.MenuResponseCurrent({indexValue}";

                            bool hasGraphic = action.Parameters.TryGetValue("itemgraphic", out object menuGraphic);
                            bool hasHue = action.Parameters.TryGetValue("itemhue", out object menuHue);

                            if (hasGraphic || hasHue)
                            {
                                ushort graphicValue = hasGraphic ? Convert.ToUInt16(menuGraphic) : (ushort)0;
                                ushort hueValue = hasHue ? Convert.ToUInt16(menuHue) : (ushort)0;
                                menuCall += $", 0x{graphicValue:X4}, 0x{hueValue:X4}";
                            }

                            menuCall += ")";
                            script.AppendLine(menuCall);
                        }
                        break;

                    case "graymenuresponse":
                        if (action.Parameters.TryGetValue("serial", out object graySerial) &&
                            action.Parameters.TryGetValue("menuid", out object grayMenuId) &&
                            action.Parameters.TryGetValue("index", out object grayIndex))
                        {
                            ushort indexValue = Convert.ToUInt16(grayIndex);

                            script.AppendLine($"API.GrayMenuResponseCurrent({indexValue})");
                        }
                        break;

                    case "useskill":
                        if (action.Parameters.TryGetValue("skill", out object skill))
                            script.AppendLine($"API.UseSkill(\"{skill}\")");
                        break;

                    case "equipitem":
                        if (action.Parameters.TryGetValue("serial", out object equipSerial))
                            script.AppendLine($"API.EquipItem(0x{equipSerial:X8})");
                        break;

                    case "replygump":
                        if (action.Parameters.TryGetValue("button", out object gumpButton))
                        {
                            bool hasSwitches = action.Parameters.TryGetValue("switches", out object switchesValue);
                            bool hasEntries = action.Parameters.TryGetValue("entries", out object entriesValue);

                            string switches = hasSwitches ? ", [" + switchesValue + "]" : (hasEntries ? ", None" : "");

                            string entries = "";
                            if (hasEntries)
                            {
                                IEnumerable<string> tuples;
                                if (entriesValue is IEnumerable<Tuple<ushort, string>> entryList)
                                {
                                    tuples = entryList.Select(e => $"({e.Item1}, {QuotePythonString(e.Item2 ?? "")})");
                                }
                                else
                                {
                                    tuples = entriesValue.ToString().Split(';')
                                        .Select(p => { string[] kv = p.Split(':', 2); return kv.Length == 2 ? $"({kv[0]}, {QuotePythonString(kv[1])})" : null; })
                                        .Where(t => t != null);
                                }
                                entries = ", [" + string.Join(", ", tuples) + "]";
                            }

                            if (action.Parameters.TryGetValue("gumpid", out object gumpId))
                                script.AppendLine($"API.ReplyGump({gumpButton}, 0x{gumpId:X8}{switches}{entries})");
                            else
                                script.AppendLine($"API.ReplyGump({gumpButton})");
                        }
                        break;

                    case "say":
                        if (action.Parameters.TryGetValue("message", out object msgText))
                            script.AppendLine($"API.Msg(\"{msgText}\")");
                        break;

                    case "partymsg":
                        if (action.Parameters.TryGetValue("message", out object partyMessage))
                            script.AppendLine($"API.PartyMsg(\"{partyMessage}\")");
                        break;

                    case "guildmsg":
                        if (action.Parameters.TryGetValue("message", out object guildMessage))
                            script.AppendLine($"API.GuildMsg(\"{guildMessage}\")");
                        break;

                    case "allymsg":
                        if (action.Parameters.TryGetValue("message", out object allyMessage))
                            script.AppendLine($"API.AllyMsg(\"{allyMessage}\")");
                        break;

                    case "whispermsg":
                        if (action.Parameters.TryGetValue("message", out object whisperMessage))
                            script.AppendLine($"API.WhisperMsg(\"{whisperMessage}\")");
                        break;

                    case "yellmsg":
                        if (action.Parameters.TryGetValue("message", out object yellMessage))
                            script.AppendLine($"API.YellMsg(\"{yellMessage}\")");
                        break;

                    case "emotemsg":
                        if (action.Parameters.TryGetValue("message", out object emoteMessage))
                            script.AppendLine($"API.EmoteMsg(\"{emoteMessage}\")");
                        break;

                    case "mount":
                        if (action.Parameters.TryGetValue("serial", out object mountSerial))
                            script.AppendLine($"API.Mount(0x{mountSerial:X8})");
                        break;

                    case "dismount":
                        script.AppendLine("API.Dismount()");
                        break;

                    case "ability":
                        if (action.Parameters.TryGetValue("ability", out object abil))
                            script.AppendLine($"API.ToggleAbility(\"{abil}\")");
                        break;


                    case "virtue":
                        if (action.Parameters.TryGetValue("virtue", out object virtueType))
                            script.AppendLine($"API.Virtue(\"{virtueType}\")");
                        break;

                    case "waitforgump":
                        if (action.Parameters.TryGetValue("id", out object gumpid))
                        {
                            script.AppendLine($"while not API.HasGump(0x{gumpid:X8}):");
                            script.AppendLine($"    API.Pause(0.1)");
                        }
                        break;

                    default:
                        script.AppendLine($"# Unknown action: {action.ActionType}");
                        break;
                }
            }

            return script.ToString();
        }
    }

    /// <summary>
    /// Represents a single recorded action
    /// </summary>
    public class RecordedAction
    {
        public string ActionType { get; }
        public Dictionary<string, object> Parameters { get; }
        public uint Timestamp { get; }
        public uint DelayFromPrevious { get; }

        public RecordedAction(string actionType, Dictionary<string, object> parameters, uint timestamp, uint delayFromPrevious)
        {
            ActionType = actionType;
            Parameters = parameters ?? new Dictionary<string, object>();
            Timestamp = timestamp;
            DelayFromPrevious = delayFromPrevious;
        }

        public override string ToString()
        {
            string paramStr = string.Join(", ", Parameters.Select(kvp => $"{kvp.Key}={kvp.Value}"));
            return $"{ActionType}({paramStr})";
        }
    }
}
