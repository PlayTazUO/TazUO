#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ClassicUO.Configuration;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.MyraWindows.Widgets.ArtTexture;
using ClassicUO.Game.UI.MyraWindows.Widgets.Search;
using ClassicUO.Utility;
using Myra.Graphics2D.UI;
using Myra.Graphics2D;

namespace ClassicUO.Game.UI.MyraWindows.Widgets.Assistant.Agents;

public static class AutoLootAgentTabContent
{
    private static readonly string[] PriorityLabels = { "Low", "Normal", "High" };

    public static Widget Build()
    {
        Profile? profile = ProfileManager.CurrentProfile;

        var root = new VerticalStackPanel { Spacing = 6 };
        string invalidRegexMessage = TazLang.Get("autoloot_invalid_regex", "Invalid regex pattern. The regex field was cleared.");

        // Enable Auto Loot + Set Grab Bag
        var topRow = new HorizontalStackPanel { Spacing = 8 };
        topRow.Widgets.Add(MyraCheckButton.CreateWithCallback(
            profile.EnableAutoLoot,
            b => profile.EnableAutoLoot = b,
            "Enable Auto Loot",
            "Auto Loot allows you to automatically pick up items from corpses based on configured criteria."));
        topRow.Widgets.Add(new MyraButton("Set Grab Bag", () =>
        {
            GameActions.Print(Client.Game.UO.World, "Target container to grab items into");
            Client.Game.UO.World.TargetManager.SetTargeting(CursorTarget.SetGrabBag, 0, TargetType.Neutral);
        }) { Tooltip = "Choose a container to grab items into" });
        root.Widgets.Add(topRow);

        // Options
        var optRow1 = new HorizontalStackPanel { Spacing = 8 };
        optRow1.Widgets.Add(MyraCheckButton.CreateWithCallback(
            profile.EnableAutoLootProgressBar,
            b => profile.EnableAutoLootProgressBar = b,
            "Enable Progress Bar",
            "Shows a progress bar gump."));

        var optRow2 = new HorizontalStackPanel { Spacing = 8 };
        optRow2.Widgets.Add(MyraCheckButton.CreateWithCallback(
            profile.AutoLootHumanCorpses,
            b => profile.AutoLootHumanCorpses = b,
            "Auto Loot Human Corpses",
            "Auto loots human corpses."));
        optRow2.Widgets.Add(MyraCheckButton.CreateWithCallback(
            profile.HueCorpseAfterAutoloot,
            b => profile.HueCorpseAfterAutoloot = b,
            "Hue Corpse After Processing",
            "Hue corpses after processing to make it easier to see if autoloot has processed them."));

        var optRow3 = new HorizontalStackPanel { Spacing = 8, VerticalAlignment = Myra.Graphics2D.UI.VerticalAlignment.Center };
        optRow3.Widgets.Add(new MyraLabel("Corpse retry delay (ms):", MyraLabel.TextStyle.P)
        {
            Tooltip = "Milliseconds before a failed corpse is retried. Minimum 1000ms.",
            VerticalAlignment = Myra.Graphics2D.UI.VerticalAlignment.Center
        });
        var retrySpinner = new SpinButton
        {
            Integer = true,
            Value = profile.AutoLootRetryDelay,
            Minimum = 1000,
            Maximum = 600000,
            MinWidth = 100,
            Tooltip = "Milliseconds before a failed corpse is retried. Minimum 1000ms."
        };
        retrySpinner.ValueChangedByUser += (_, _) =>
            profile.AutoLootRetryDelay = (int)Math.Clamp(retrySpinner.Value ?? 5000f, 1000f, 600000f);
        optRow3.Widgets.Add(retrySpinner);
        optRow3.Widgets.Add(MyraCheckButton.CreateWithCallback(
            profile.DisableAutolootCorpseRetry,
            b => profile.DisableAutolootCorpseRetry = b,
            TazLang.Get("autoloot_disableretry"),
            TazLang.Get("autoloot_disableretry_tooltip")));

        root.Widgets.Add(new VisualContainer(
            new VisualContainerProps { LabelText = "Options:" },
            optRow1,
            optRow2,
            optRow3
        ));

        // Auto skinning section
        var skinGraphicsBox = new MyraInputBox
        {
            Text = profile.AutoSkinningKnifeGraphics,
            MinWidth = 250,
            Tooltip = TazLang.Get("autoskinning_graphics_tooltip", "Graphic IDs of knives/daggers used to skin corpses. The first one found in your backpack is used. Separate multiple with ';'. Accepts hex (0x0F52) or decimal.")
        };

        var skinRow = new HorizontalStackPanel { Spacing = 8, VerticalAlignment = Myra.Graphics2D.UI.VerticalAlignment.Center };
        skinRow.Widgets.Add(MyraCheckButton.CreateWithCallback(
            profile.EnableAutoSkinning,
            b => profile.EnableAutoSkinning = b,
            TazLang.Get("autoskinning_enable", "Enable Auto Skinning"),
            TazLang.Get("autoskinning_enable_tooltip", "When a corpse is opened, automatically use a knife/dagger from the graphic list below on it (double clicks the knife and targets the corpse). Uses the action queue.")));
        skinRow.Widgets.Add(MyraCheckButton.CreateWithCallback(
            profile.AutoSkinningHumanCorpses,
            b => profile.AutoSkinningHumanCorpses = b,
            TazLang.Get("autoskinning_humancorpses", "Skin Human Corpses"),
            TazLang.Get("autoskinning_humancorpses_tooltip", "Also auto skin human/humanoid corpses.")));
        skinRow.Widgets.Add(new MyraButton(TazLang.Get("autoskinning_targetweapon", "Target Skinning Weapon"), () =>
        {
            World.Instance.TargetManager.SetTargeting(targeted =>
            {
                if (targeted is Entity entity && SerialHelper.IsItem(entity))
                {
                    string appended = AppendSkinningGraphic(profile.AutoSkinningKnifeGraphics, entity.Graphic);
                    profile.AutoSkinningKnifeGraphics = appended;
                    skinGraphicsBox.Text = appended;
                }
            });
        }) { Tooltip = TazLang.Get("autoskinning_targetweapon_tooltip", "Target a weapon to add its graphic to the skinning knife list.") });

        var skinGraphicsRow = new HorizontalStackPanel { Spacing = 8, VerticalAlignment = Myra.Graphics2D.UI.VerticalAlignment.Center };
        skinGraphicsRow.Widgets.Add(new MyraLabel(TazLang.Get("autoskinning_graphics", "Knife graphic IDs:"), MyraLabel.TextStyle.P)
        {
            Tooltip = TazLang.Get("autoskinning_graphics_tooltip", "Graphic IDs of knives/daggers used to skin corpses. The first one found in your backpack is used. Separate multiple with ';'. Accepts hex (0x0F52) or decimal."),
            VerticalAlignment = Myra.Graphics2D.UI.VerticalAlignment.Center
        });
        skinGraphicsBox.TextChangedByUser += (_, _) => profile.AutoSkinningKnifeGraphics = skinGraphicsBox.Text;
        skinGraphicsRow.Widgets.Add(skinGraphicsBox);

        root.Widgets.Add(new VisualContainer(
            new VisualContainerProps { LabelText = TazLang.Get("autoskinning_title", "Auto Skinning") },
            skinRow,
            skinGraphicsRow
        ));

        // Entries panel (declared early so the loot-list selector callbacks can rebuild it).
        var entriesPanel = new VerticalStackPanel { Spacing = 4 };

        // Loot list selection
        root.Widgets.Add(new MyraSpacer(15, 5));
        root.Widgets.Add(new MyraLabel("Loot Lists:", MyraLabel.TextStyle.H2));

        var listSelectRow = new HorizontalStackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center };

        var listCombo = new ComboView { MinWidth = 160, VerticalAlignment = VerticalAlignment.Center };
        bool suppressListEvent = false;
        MyraButton deleteListBtn = null!;

        void RefreshListCombo()
        {
            suppressListEvent = true;
            listCombo.ListView.Widgets.Clear();

            IReadOnlyList<AutoLootManager.AutoLootList> lists = AutoLootManager.Instance.Lists;
            int selectedIdx = 0;
            for (int i = 0; i < lists.Count; i++)
            {
                listCombo.ListView.Widgets.Add(new Label { Text = lists[i].Name });
                if (lists[i] == AutoLootManager.Instance.CurrentList) selectedIdx = i;
            }

            if (lists.Count > 0) listCombo.ListView.SelectedIndex = selectedIdx;
            if (deleteListBtn != null) deleteListBtn.Enabled = lists.Count > 1;
            suppressListEvent = false;
        }

        listCombo.ListView.SelectedIndexChanged += (_, _) =>
        {
            if (suppressListEvent) return;

            int? idx = listCombo.ListView.SelectedIndex;
            IReadOnlyList<AutoLootManager.AutoLootList> lists = AutoLootManager.Instance.Lists;
            if (idx.HasValue && idx.Value >= 0 && idx.Value < lists.Count)
            {
                AutoLootManager.Instance.SelectList(lists[idx.Value]);
                BuildEntriesList();
            }
        };
        listSelectRow.Widgets.Add(listCombo);

        listSelectRow.Widgets.Add(new MyraButton("New", () =>
        {
            var nameBox = new MyraInputBox { HintText = "List name", Width = 220 };
            new MyraDialog("New Loot List", nameBox, ok =>
            {
                if (!ok) return;
                AutoLootManager.Instance.AddList(nameBox.Text);
                RefreshListCombo();
                BuildEntriesList();
            });
        }) { Tooltip = "Create a new loot list and switch to it." });

        listSelectRow.Widgets.Add(new MyraButton("Rename", () =>
        {
            AutoLootManager.AutoLootList current = AutoLootManager.Instance.CurrentList;
            var nameBox = new MyraInputBox { Text = current.Name, HintText = "List name", Width = 220 };
            new MyraDialog("Rename Loot List", nameBox, ok =>
            {
                if (!ok || string.IsNullOrWhiteSpace(nameBox.Text)) return;
                AutoLootManager.Instance.RenameList(current, nameBox.Text);
                RefreshListCombo();
            });
        }) { Tooltip = "Rename the selected loot list." });

        deleteListBtn = new MyraButton("Delete List", () =>
        {
            if (AutoLootManager.Instance.Lists.Count <= 1)
            {
                GameActions.Print("You must have at least one loot list.", Constants.HUE_ERROR);
                return;
            }

            AutoLootManager.AutoLootList current = AutoLootManager.Instance.CurrentList;
            new MyraDialog("Delete Loot List",
                new MyraLabel($"Delete list \"{current.Name}\" and all of its entries?", MyraLabel.TextStyle.P),
                ok =>
                {
                    if (!ok || !AutoLootManager.Instance.DeleteList(current)) return;
                    RefreshListCombo();
                    BuildEntriesList();
                });
        }) { Tooltip = "Delete the selected loot list. At least one list must remain." };
        listSelectRow.Widgets.Add(MyraStyle.ApplyButtonDangerStyle(deleteListBtn));

        root.Widgets.Add(listSelectRow);

        // Entries section
        root.Widgets.Add(new MyraSpacer(15, 5));
        root.Widgets.Add(new MyraLabel("Entries:", MyraLabel.TextStyle.H2));

        void BuildEntriesList()
        {
            entriesPanel.Widgets.Clear();
            List<AutoLootManager.AutoLootConfigEntry>? entries = AutoLootManager.Instance.AutoLootEntries;

            if (entries.Count == 0)
            {
                entriesPanel.Widgets.Add(new MyraLabel("No entries configured.", MyraLabel.TextStyle.P));
                return;
            }

            var grid = new MyraGrid();
            grid.SetupWithHeaders(
                GridColumnInfo.Auto("Art"),
                GridColumnInfo.Auto("Graphic"),
                GridColumnInfo.Auto("Hue"),
                GridColumnInfo.Auto("Regex"),
                GridColumnInfo.Auto("Priority"),
                GridColumnInfo.Auto("Max"),
                GridColumnInfo.Fill("Destination"),
                GridColumnInfo.Auto("Order"),
                GridColumnInfo.Auto("Actions")
            );

            int dataRow = 1;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                AutoLootManager.AutoLootConfigEntry entry = entries[i];

                // Art image (col 0)
                if (entry.Graphic is > 0 and < ushort.MaxValue)
                    grid.AddWidget(new MyraArtTexture((uint)entry.Graphic) { Tooltip = entry.Name, Margin = new Thickness(2, 0) }, dataRow, 0);
                else
                {
                    var nameBox = new MyraInputBox
                    {
                        Text = entry.Name,
                        HintText = "Name",
                        Tooltip = "Display name for this entry.",
                        MinWidth = 80,
                    };
                    nameBox.TextChangedByUser += (_, _) => entry.Name = nameBox.Text;
                    grid.AddWidget(nameBox, dataRow, 0);
                }

                // Graphic
                var graphicBox = new MyraInputBox
                {
                    Text = entry.Graphic == ushort.MaxValue ? "-1" : entry.Graphic.ToString(),
                    Tooltip = "Item graphic ID. Set to -1 to match any graphic.",
                };
                graphicBox.TextChangedByUser += (_, _) =>
                {
                    if (StringHelper.TryParseInt(graphicBox.Text, out int g))
                        entry.Graphic = g == -1 ? ushort.MaxValue : g;
                };
                grid.AddWidget(graphicBox, dataRow, 1);

                // Hue
                var hueBox = MyraInputBox.Hue(entry.Hue);
                hueBox.TextChangedByUser += (_, _) =>
                {
                    if (MyraInputBox.TryParseHue(hueBox.Text, out ushort hue))
                        entry.Hue = hue;
                };
                grid.AddWidget(hueBox, dataRow, 2);

                // Regex edit — opens a MyraDialog (own Desktop, registered with UIManager)
                grid.AddWidget(new MyraButton("Edit Regex", () =>
                {
                    var regexInput = new MyraInputBox
                    {
                        Text = entry.RegexSearch ?? "",
                        Multiline = true,
                        Width = 300,
                        Height = 80,
                        Tooltip = "Regex to match against item name and properties."
                    };
                    new MyraDialog("Edit Regex", regexInput,
                        ok =>
                        {
                            if (ok)
                                entry.RegexSearch = regexInput.Text;
                        },
                        () =>
                        {
                            if (RegexHelper.IsValid(regexInput.Text))
                                return true;

                            GameActions.Print(invalidRegexMessage, Constants.HUE_ERROR);
                            regexInput.Text = string.Empty;

                            return false;
                        });
                }), dataRow, 3);

                // Priority cycle: < label >
                var priorityLabel = new MyraLabel(PriorityLabels[(int)entry.Priority], MyraLabel.TextStyle.P);
                var priorityRow = new HorizontalStackPanel { Spacing = 2 };
                priorityRow.Widgets.Add(new MyraButton("<", () =>
                {
                    int p = ((int)entry.Priority - 1 + PriorityLabels.Length) % PriorityLabels.Length;
                    entry.Priority = (AutoLootManager.AutoLootPriority)p;
                    priorityLabel.Text = PriorityLabels[p];
                }));
                priorityRow.Widgets.Add(priorityLabel);
                priorityRow.Widgets.Add(new MyraButton(">", () =>
                {
                    int p = ((int)entry.Priority + 1) % PriorityLabels.Length;
                    entry.Priority = (AutoLootManager.AutoLootPriority)p;
                    priorityLabel.Text = PriorityLabels[p];
                }));
                grid.AddWidget(priorityRow, dataRow, 4);

                // Max amount to keep in the destination (0 = no limit)
                var maxBox = new MyraInputBox
                {
                    Text = entry.MaxAmount.ToString(),
                    Tooltip = "Max matching items to keep in the destination container. Counts items already in the destination.\n(0 = no limit)",
                    Width = 70,
                };
                maxBox.TextChangedByUser += (_, _) =>
                {
                    if (int.TryParse(maxBox.Text, out int max) && max >= 0)
                        entry.MaxAmount = max;
                };
                grid.AddWidget(maxBox, dataRow, 5);

                // Destination box + Target button
                var destCell = new HorizontalStackPanel { Spacing = 4 };
                var destBox = new MyraInputBox
                {
                    Text = entry.DestinationContainer == 0 ? "" : $"0x{entry.DestinationContainer:X}",
                    HintText = "Serial (hex)",
                    Tooltip = "Destination container serial (hex). Leave empty to use grab bag.",
                    MinWidth = 100,
                };
                destBox.TextChangedByUser += (_, _) =>
                {
                    if (string.IsNullOrWhiteSpace(destBox.Text))
                        entry.DestinationContainer = 0;
                    else if (uint.TryParse(destBox.Text.Replace("0x", "").Replace("0X", ""), NumberStyles.HexNumber, null, out uint serial))
                        entry.DestinationContainer = serial;
                };
                StackPanel.SetProportionType(destBox, ProportionType.Fill);
                destCell.Widgets.Add(destBox);
                destCell.Widgets.Add(new MyraButton("Target", () =>
                {
                    World.Instance.TargetManager.SetTargeting(targeted =>
                    {
                        if (targeted is Entity e && SerialHelper.IsItem(e))
                        {
                            entry.DestinationContainer = e.Serial;
                            destBox.Text = $"0x{e.Serial:X}";
                        }
                    });
                }) { Tooltip = "Target a container to use as the destination for this entry." });
                grid.AddWidget(destCell, dataRow, 6);

                // Up / Down reorder buttons (col 6)
                // Display is reversed: i = entries.Count-1 is top row, i=0 is bottom row.
                // "Up" in display = swap with i+1 in list; "Down" = swap with i-1.
                var orderRow = new HorizontalStackPanel { Spacing = 2 };
                var upBtn = new MyraButton("<", () =>
                {
                    int idx = entries.IndexOf(entry);
                    if (idx < entries.Count - 1)
                    {
                        (entries[idx], entries[idx + 1]) = (entries[idx + 1], entries[idx]);
                        BuildEntriesList();
                    }
                }) { Tooltip = "Move up" };
                var downBtn = new MyraButton(">", () =>
                {
                    int idx = entries.IndexOf(entry);
                    if (idx > 0)
                    {
                        (entries[idx], entries[idx - 1]) = (entries[idx - 1], entries[idx]);
                        BuildEntriesList();
                    }
                }) { Tooltip = "Move down" };
                if (i == entries.Count - 1) upBtn.Enabled = false;
                if (i == 0) downBtn.Enabled = false;
                orderRow.Widgets.Add(upBtn);
                orderRow.Widgets.Add(downBtn);
                grid.AddWidget(orderRow, dataRow, 7);

                var delBtn = new MyraButton("Delete", () =>
                {
                    AutoLootManager.Instance.TryRemoveAutoLootEntry(entry.Uid);
                    BuildEntriesList();
                });
                delBtn.VerticalAlignment = VerticalAlignment.Center;
                grid.AddWidget(MyraStyle.ApplyButtonDangerStyle(delBtn), dataRow, 8);

                dataRow += 1;
            }

            entriesPanel.Widgets.Add(grid);
        }

        BuildEntriesList();
        RefreshListCombo();

        // Add entry inline panel
        var addEntryPanel = new VerticalStackPanel { Visible = false, Spacing = 4 };
        var newNameBox = new MyraInputBox { HintText = "Name", Width = 100 };
        var newGraphicBox = new MyraInputBox { HintText = "Graphic ID", Width = 100, Tooltip = "Graphic (-1 = any)" };
        var newHueBox = MyraInputBox.Hue(ushort.MaxValue, 100, "Hue (-1 = any)");
        var newRegexBox = new MyraInputBox { HintText = "Regex (optional)", Width = 200 };
        var newMaxBox = new MyraInputBox { HintText = "Max (0 = no limit)", Width = 100, Tooltip = "Max matching items to keep in the destination container. 0 = no limit." };

        var addFieldsRow = new HorizontalStackPanel { Spacing = 4 };
        addFieldsRow.Widgets.Add(new MyraLabel("Name:", MyraLabel.TextStyle.P));
        addFieldsRow.Widgets.Add(newNameBox);
        addFieldsRow.Widgets.Add(new MyraLabel("Graphic:", MyraLabel.TextStyle.P));
        addFieldsRow.Widgets.Add(newGraphicBox);
        addFieldsRow.Widgets.Add(new MyraLabel("Hue:", MyraLabel.TextStyle.P));
        addFieldsRow.Widgets.Add(newHueBox);
        addFieldsRow.Widgets.Add(new MyraLabel("Regex:", MyraLabel.TextStyle.P));
        addFieldsRow.Widgets.Add(newRegexBox);
        addFieldsRow.Widgets.Add(new MyraLabel("Max:", MyraLabel.TextStyle.P));
        addFieldsRow.Widgets.Add(newMaxBox);

        void AddNewEntry()
        {
            if (!StringHelper.TryParseInt(newGraphicBox.Text, out int graphic))
                return;

            if (graphic > ushort.MaxValue)
                return;

            if (graphic == -1)
                graphic = ushort.MaxValue;

            if (!MyraInputBox.TryParseHue(newHueBox.Text, out ushort hue))
                hue = ushort.MaxValue;

            if (!RegexHelper.IsValid(newRegexBox.Text))
            {
                GameActions.Print(invalidRegexMessage, Constants.HUE_ERROR);
                newRegexBox.Text = "";

                return;
            }

            string regex = newRegexBox.Text;
            int maxAmount = int.TryParse(newMaxBox.Text, out int parsedMax) ? parsedMax : 0;

            AgentEntryWarning.ConfirmIfMatchesAllItems(
                AutoLootManager.AutoLootConfigEntry.MatchesAllItems(graphic, hue, regex),
                () =>
                {
                    AutoLootManager.AutoLootConfigEntry? entry = AutoLootManager.Instance.AddAutoLootEntry((ushort)graphic, hue, newNameBox.Text);
                    if (entry == null) return;

                    entry.RegexSearch = regex;
                    entry.MaxAmount = maxAmount;

                    newNameBox.Text = "";
                    newGraphicBox.Text = "";
                    newHueBox.Text = "";
                    newRegexBox.Text = "";
                    newMaxBox.Text = "";
                    addEntryPanel.Visible = false;
                    BuildEntriesList();
                }
            );
        }

        var addConfirmRow = new HorizontalStackPanel { Spacing = 4 };
        addConfirmRow.Widgets.Add(new MyraButton("Add", AddNewEntry));
        addConfirmRow.Widgets.Add(new MyraButton("Cancel", () =>
        {
            addEntryPanel.Visible = false;
            newGraphicBox.Text = "";
            newHueBox.Text = "";
            newRegexBox.Text = "";
        }));

        addEntryPanel.Widgets.Add(new MyraLabel("Add New Entry:", MyraLabel.TextStyle.H3));
        addEntryPanel.Widgets.Add(addFieldsRow);
        addEntryPanel.Widgets.Add(addConfirmRow);

        // Import from character combo
        Dictionary<string, List<AutoLootManager.AutoLootConfigEntry>> otherConfigs = AutoLootManager.Instance.GetOtherCharacterConfigs();
        var importChoices = new Dictionary<string, (string CharacterName, List<AutoLootManager.AutoLootConfigEntry> Configs)>();
        var importLabels = new List<string>();

        foreach (KeyValuePair<string, List<AutoLootManager.AutoLootConfigEntry>> kv in otherConfigs.OrderBy(c => c.Key))
        {
            string label = $"{kv.Key} ({kv.Value.Count} items)";
            importLabels.Add(label);
            importChoices[label] = (kv.Key, kv.Value);
        }

        // Action buttons
        var actionRow = new HorizontalStackPanel { Spacing = 6 };
        actionRow.Widgets.Add(new MyraButton("Import", () =>
        {
            string? json = Clipboard.GetClipboardText();
            if (json.NotNullNotEmpty() && AutoLootManager.Instance.ImportFromJson(json))
            {
                GameActions.Print("Imported loot list!", Constants.HUE_SUCCESS);
                BuildEntriesList();
                return;
            }
            GameActions.Print("Your clipboard does not have a valid export copied.", Constants.HUE_ERROR);
        }) { Tooltip = "Import from clipboard (must have a valid export copied)." });

        actionRow.Widgets.Add(new MyraButton("Export", () =>
        {
            AutoLootManager.Instance.GetJsonExport()?.CopyToClipboard();
            GameActions.Print("Exported loot list to your clipboard!", Constants.HUE_SUCCESS);
        }) { Tooltip = "Export your list to clipboard." });

        var importCharCombo = new ContainsLevenshteinComboBox(importLabels, label =>
        {
            if (label == null || !importChoices.TryGetValue(label, out var choice))
                return;

            AutoLootManager.Instance.ImportFromOtherCharacter(choice.CharacterName, choice.Configs);
            BuildEntriesList();
        })
        {
            MinWidth = 250,
            VerticalAlignment = VerticalAlignment.Center,
            PlaceholderText = importLabels.Count > 0
                ? "Import from Character"
                : "No other character configurations found.",
            Tooltip = "Import autoloot configuration from another character."
        };

        MyraStyle.ApplySearchComboBoxPopupBorder(importCharCombo);
        actionRow.Widgets.Add(importCharCombo);

        actionRow.Widgets.Add(new MyraButton("Add Manual Entry", () => addEntryPanel.Visible = !addEntryPanel.Visible));
        actionRow.Widgets.Add(new MyraButton("Add from Target", () =>
        {
            World.Instance.TargetManager.SetTargeting(targeted =>
            {
                if (targeted is Entity entity && SerialHelper.IsItem(entity))
                {
                    AgentEntryWarning.ConfirmIfMatchesAllItems(
                        AutoLootManager.AutoLootConfigEntry.MatchesAllItems(entity.Graphic, entity.Hue, string.Empty),
                        () =>
                        {
                            AutoLootManager.Instance.AddAutoLootEntry(entity.Graphic, entity.Hue, entity.Name);
                            BuildEntriesList();
                        }
                    );
                }
            });
        }) { Tooltip = "Target an item to add it to the loot list." });

        root.Widgets.Add(actionRow);
        root.Widgets.Add(addEntryPanel);
        root.Widgets.Add(new ScrollViewer { MaxHeight = 300, Content = entriesPanel });

        return root;
    }

    /// <summary>
    /// Appends <paramref name="graphic"/> (formatted as hex) to a ';'-separated skinning graphic
    /// list, skipping it if an equal value is already present.
    /// </summary>
    private static string AppendSkinningGraphic(string current, ushort graphic)
    {
        current ??= string.Empty;

        foreach (string part in current.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (StringHelper.TryParseInt(part, out int existing) && existing == graphic)
                return current;

        string entry = $"0x{graphic:X4}";
        return string.IsNullOrWhiteSpace(current) ? entry : $"{current.TrimEnd(';', ' ')};{entry}";
    }
}
