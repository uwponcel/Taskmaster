using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Taskmaster.Models;
using Taskmaster.Services;
using Taskmaster.Settings;
using Taskmaster.UI.Controls;

namespace Taskmaster.UI
{
    public class TaskmasterWindow : StandardWindow
    {
        private const int WindowWidth = 550;
        private const int WindowHeight = 560;
        private const int MinWindowWidth = 550;
        private const int MinWindowHeight = 360;
        private const int ListTop = 36;
        private const int ActionBarHeight = 40;
        private const int ActionBarPadding = 6;
        private const int ActionControlGap = 4;
        private const int ListActionBarGap = 4;
        private static readonly TimeSpan WindowFadeSettleDelay = TimeSpan.FromMilliseconds(250);

        private readonly TaskStore _store;
        private readonly ModuleSettings _settings;
        private readonly TabStrip _tabStrip;
        private readonly TaskListPanel _listPanel;
        private readonly IconButton _hideDoneBtn;
        private readonly IconButton _lockBtn;
        private readonly IconButton _checkAllBtn;
        private readonly Panel _actionBar;
        private readonly Panel _actionBarSeparator;
        private readonly IconButton _addPresetBtn;
        private readonly StandardButton _addTaskBtn;
        private readonly Label _emptyLabel;
        private TextBox _renameBox;
        private Guid? _renamingTabId;
        private Guid? _activeTabId;
        private TaskmasterSizing _sizing;
        private bool _hideDone;
        private bool _locked;
        private DateTime? _applyUnfocusedOpacityAtUtc;
        // WindowBase2's base ctor sets Size, which synchronously fires OnResized before
        // this subclass's own ctor body (and therefore the fields above) has run - guard
        // against that half-constructed callback, same lesson as Maestro's PracticeWindow.
        private bool _isConstructed;

        public TaskmasterWindow(TaskStore store, ModuleSettings settings)
            : base(TaskmasterTheme.CreateWindowBackground(WindowWidth, WindowHeight),
                   new Rectangle(0, 0, WindowWidth, WindowHeight),
                   new Rectangle(10, 30, WindowWidth - 20, WindowHeight - 40))
        {
            _store = store;
            _settings = settings;
            _sizing = new TaskmasterSizing(
                _settings.InterfaceScale.Value,
                _settings.TextScale.Value);

            Parent = GameService.Graphics.SpriteScreen;
            Title = "Taskmaster";
            Emblem = Module.Instance.ContentsManager.GetTexture("taskmaster-emblem.png");
            Id = "Taskmaster_MainWindow";
            SavesPosition = true;
            SavesSize = true;
            CanResize = true;
            CanCloseWithEscape = false;

            _actionBar = new Panel
            {
                Parent = this,
                BackgroundColor = TaskmasterTheme.ActionBarFill
            };
            _actionBarSeparator = new Panel
            {
                Parent = _actionBar,
                Height = 1,
                BackgroundColor = TaskmasterTheme.SubtleBorder
            };

            _hideDoneBtn = new IconButton(TaskmasterIcons.Eye, TaskmasterTheme.IconGlyph)
            {
                Parent = _actionBar,
                Selected = _hideDone,
                BasicTooltipText = "Hide completed tasks and fully completed tabs"
            };
            _lockBtn = new IconButton(TaskmasterIcons.Lock, TaskmasterTheme.IconGlyph)
            {
                Parent = _actionBar,
                Selected = _locked,
                BasicTooltipText = "Lock tasks (checking still works)"
            };
            _checkAllBtn = new IconButton(TaskmasterIcons.Check, TaskmasterTheme.IconGlyph)
            {
                Parent = _actionBar,
                BasicTooltipText = "Check all tasks in this tab"
            };

            _addTaskBtn = new StandardButton
            {
                Parent = _actionBar,
                Text = "+  Add task"
            };
            _addPresetBtn = new IconButton(
                TaskmasterIcons.ChevronDown,
                TaskmasterTheme.IconGlyph)
            {
                Parent = _actionBar,
                BasicTooltipText = "Add preset"
            };
            UpdateAddTaskButtonState();

            _tabStrip = new TabStrip
            {
                Parent = this,
                Locked = _locked,
                Sizing = _sizing
            };

            _listPanel = new TaskListPanel
            {
                Parent = this,
                HideDone = _hideDone,
                Locked = _locked,
                DragReorderingEnabled = _settings.EnableDragReordering.Value,
                Sizing = _sizing
            };

            _emptyLabel = new Label
            {
                Parent = this,
                Text = "Create your first tab with the + in the top right corner",
                TextColor = TaskmasterTheme.DimText,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Middle,
                Visible = false
            };

            ApplySizing();
            RelayoutChildren();
            WireEvents();
            SelectInitialTab();
            RefreshAll();
            _isConstructed = true;
        }

        /// <summary>Repositions/resizes children to fill the current content region - called
        /// once at construction and again whenever the user resizes the window.</summary>
        private void RelayoutChildren()
        {
            int listTop = _tabStrip.Height + _sizing.Px(4);
            int actionBarHeight = _sizing.Px(ActionBarHeight);
            int listActionBarGap = _sizing.Px(ListActionBarGap);

            _tabStrip.Location = Point.Zero;
            _tabStrip.Width = ContentRegion.Width;

            _actionBar.Location = new Point(0, Math.Max(0, ContentRegion.Height - actionBarHeight));
            _actionBar.Size = new Point(ContentRegion.Width, actionBarHeight);
            _actionBarSeparator.Width = _actionBar.Width;
            RelayoutActionBarControls();

            _listPanel.Location = new Point(0, listTop);
            _listPanel.Width = ContentRegion.Width;
            _listPanel.Height = Math.Max(0, _actionBar.Top - listTop - listActionBarGap);
            // Existing rows/buttons were built with a fixed Width at the time they were
            // added to the FlowPanel - resizing the panel itself doesn't resize them
            // retroactively, so rebuild to pick up the new width immediately instead of
            // waiting for the next tab switch (which rebuilds anyway).
            _listPanel.Rebuild();

            _emptyLabel.Width = ContentRegion.Width;
            _emptyLabel.Location = new Point(
                0,
                listTop + _listPanel.Height / 2 - _emptyLabel.Height / 2);
            RelayoutTabRenameBox();
        }

        private void RelayoutActionBarControls()
        {
            int padding = _sizing.Px(ActionBarPadding);
            int controlY = (_actionBar.Height - _hideDoneBtn.Height) / 2;
            _hideDoneBtn.Location = new Point(padding, controlY);
            _lockBtn.Location = new Point(
                _hideDoneBtn.Right + _sizing.Px(ActionControlGap),
                controlY);
            _checkAllBtn.Location = new Point(
                _lockBtn.Right + _sizing.Px(ActionControlGap),
                controlY);
            _addTaskBtn.Location = new Point(
                Math.Max(padding, _actionBar.Width - _addTaskBtn.Width - padding),
                (_actionBar.Height - _addTaskBtn.Height) / 2);
            _addPresetBtn.Location = new Point(
                Math.Max(padding, _addTaskBtn.Left - _sizing.Px(ActionControlGap) - _addPresetBtn.Width),
                (_actionBar.Height - _addPresetBtn.Height) / 2);
        }

        private void RelayoutTabRenameBox()
        {
            if (_renameBox == null || !_renamingTabId.HasValue) return;
            if (!_tabStrip.TryGetTabEditBounds(_renamingTabId.Value, out var tabBounds))
            {
                _renameBox.Visible = false;
                return;
            }

            _renameBox.Visible = true;
            _renameBox.Location = new Point(
                _tabStrip.Left + tabBounds.X,
                _tabStrip.Top + tabBounds.Y);
            _renameBox.Size = new Point(tabBounds.Width, tabBounds.Height);
        }

        protected override void OnResized(ResizedEventArgs e)
        {
            base.OnResized(e);
            if (!_isConstructed) return;
            int correctedWidth = Math.Max(_sizing.Px(MinWindowWidth), Width);
            int correctedHeight = Math.Max(_sizing.Px(MinWindowHeight), Height);
            if (correctedWidth != Width || correctedHeight != Height)
            {
                Size = new Point(correctedWidth, correctedHeight);
                return;
            }
            RelayoutChildren();
        }

        private void WireEvents()
        {
            // Apply immediately instead of waiting for the next mouse enter/leave -
            // skip it while the cursor is actively over the window so it doesn't
            // fight the OnMouseEntered override's forced Opacity = 1f.
            _settings.UnfocusedOpacity.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(_settings.UnfocusedOpacity.Value) && !MouseOver)
                    Opacity = _settings.UnfocusedOpacity.Value;
            };

            _settings.InterfaceScale.PropertyChanged += (s, e) => ApplySizingAndRelayout();
            _settings.TextScale.PropertyChanged += (s, e) => ApplySizingAndRelayout();
            _settings.EnableDragReordering.PropertyChanged += (s, e) =>
                _listPanel.DragReorderingEnabled = _settings.EnableDragReordering.Value;

            _hideDoneBtn.Click += (s, e) =>
            {
                _hideDone = !_hideDone;
                _hideDoneBtn.Selected = _hideDone;
                _listPanel.HideDone = _hideDone;
                // Tab-level hiding (ShouldHideTab) is only recomputed inside RefreshAll -
                // without this, a fully-completed tab wouldn't disappear from the strip
                // until the next unrelated event happened to call RefreshAll (e.g.
                // switching tabs), so toggling this button looked like it did nothing.
                RefreshAll();
            };

            _lockBtn.Click += (s, e) =>
            {
                _locked = !_locked;
                _lockBtn.Selected = _locked;
                _listPanel.Locked = _locked;
                _tabStrip.Locked = _locked;
                UpdateAddTaskButtonState();
            };

            _addTaskBtn.Click += (s, e) => AddTaskToActiveTab();
            _addPresetBtn.Click += (s, e) => ShowPresetMenu();
            _checkAllBtn.Click += (s, e) => ToggleAllTasksInActiveTab();

            _tabStrip.TabClicked += tab => { _activeTabId = tab.Id; RefreshAll(); };
            _tabStrip.AddClicked += AddTab;
            _tabStrip.TabRightClicked += ShowTabMenu;
            _tabStrip.TabReordered += (tab, newIndex) =>
            {
                _store.Tabs.Remove(tab);
                _store.Tabs.Insert(Math.Min(newIndex, _store.Tabs.Count), tab);
                for (int i = 0; i < _store.Tabs.Count; i++) _store.Tabs[i].Order = i;
                MarkDirtyAndRefresh();
            };

            _listPanel.DataChanged += MarkDirtyAndRefresh;
            _listPanel.TaskContextMenuRequested += ShowTaskMenu;
            _listPanel.CopyToClipboardRequested += task =>
                ClipboardUtil.WindowsClipboardService.SetTextAsync(
                    TaskPresetService.ResolveClipboardContent(task, DateTime.UtcNow));
        }

        /// <summary>A fully-completed tab (all tasks done, at least one task) is hidden
        /// alongside individual completed tasks when hiding completed items - an empty tab is
        /// never hidden this way, only one whose tasks are all checked off.</summary>
        private bool ShouldHideTab(TodoTab tab) =>
            _hideDone && tab.TotalCount > 0 && tab.Tasks.All(task => task.IsFullyDone);

        private TodoTab ActiveTab
        {
            get
            {
                var visible = _store.Tabs.Where(t => !ShouldHideTab(t)).OrderBy(t => t.Order).ToList();
                var match = visible.FirstOrDefault(t => t.Id == _activeTabId);
                if (match != null) return match;

                // The active tab just got hidden (its last task was completed, or
                // hide-done was toggled on) - prefer the next visible tab after where
                // it was, or the previous one if it was last, same convention as
                // deleting the active tab, before falling back to the first visible tab.
                var wasActive = _store.Tabs.FirstOrDefault(t => t.Id == _activeTabId);
                if (wasActive != null)
                {
                    var allOrdered = _store.Tabs.OrderBy(t => t.Order).ToList();
                    int idx = allOrdered.IndexOf(wasActive);
                    for (int i = idx + 1; i < allOrdered.Count; i++)
                        if (!ShouldHideTab(allOrdered[i])) return allOrdered[i];
                    for (int i = idx - 1; i >= 0; i--)
                        if (!ShouldHideTab(allOrdered[i])) return allOrdered[i];
                }
                return visible.FirstOrDefault();
            }
        }

        private void SelectInitialTab()
        {
            _activeTabId = _store.Tabs.OrderBy(t => t.Order).FirstOrDefault()?.Id;
        }

        private void MarkDirtyAndRefresh()
        {
            _store.MarkDirty(DateTime.UtcNow);
            RefreshAll();
        }

        private void RefreshAll()
        {
            var visibleTabs = _store.Tabs.Where(t => !ShouldHideTab(t)).OrderBy(t => t.Order).ToList();
            _tabStrip.SetTabs(visibleTabs);
            var active = ActiveTab;
            _activeTabId = active?.Id;
            _tabStrip.ActiveTabId = _activeTabId;
            _listPanel.ShowTab(active);
            _emptyLabel.Visible = visibleTabs.Count == 0;
            _emptyLabel.Text = _store.Tabs.Count == 0
                ? "Create your first tab with the + in the top right corner"
                : "All tabs are complete - toggle the eye to show them";
            _listPanel.Visible = active != null;
            UpdateAddTaskButtonState();
            RelayoutTabRenameBox();
        }

        /// <summary>Called by Module once per minute and right after Show(): reset pass + countdowns.</summary>
        public void OnMinuteTick(DateTime nowUtc)
        {
            int applied = ResetEngine.ApplyResets(_store.Tabs, nowUtc);
            if (applied > 0)
            {
                _store.MarkDirty(nowUtc);
                RefreshAll();
            }
            else
            {
                _listPanel.RefreshCountdowns(nowUtc);
                _tabStrip.Invalidate();
            }
        }

        private void AddTab()
        {
            if (_locked) return;
            var tab = new TodoTab { Name = "New tab", Order = _store.Tabs.Count };
            _store.Tabs.Add(tab);
            _activeTabId = tab.Id;
            MarkDirtyAndRefresh();
            BeginRenameTab(tab, isNew: true);
        }

        private void UpdateAddTaskButtonState()
        {
            var activeTab = ActiveTab;
            bool hasActiveTab = activeTab != null;
            bool hasTasks = activeTab?.Tasks.Count > 0;
            bool allTasksComplete =
                hasTasks && activeTab.Tasks.All(task => task.IsFullyDone);
            _addTaskBtn.Enabled = !_locked && hasActiveTab;
            _addPresetBtn.Enabled = !_locked && hasActiveTab;
            _checkAllBtn.Enabled = hasTasks;
            _checkAllBtn.Selected = allTasksComplete;
            _addTaskBtn.BasicTooltipText = _locked
                ? "Locked - unlock to add tasks"
                : hasActiveTab ? null : "Add a tab first";
            _addPresetBtn.BasicTooltipText = _locked
                ? "Locked - unlock to add presets"
                : hasActiveTab ? "Add preset" : "Add a tab first";
            _checkAllBtn.BasicTooltipText = !hasActiveTab
                ? "Add a tab first"
                : !hasTasks
                    ? "Add a task first"
                    : allTasksComplete
                        ? "Uncheck all tasks in this tab"
                        : "Check all tasks in this tab";
        }

        private void ToggleAllTasksInActiveTab()
        {
            var tab = ActiveTab;
            if (tab == null || tab.Tasks.Count == 0) return;

            var nowUtc = DateTime.UtcNow;
            bool allTasksComplete = tab.Tasks.All(task => task.IsFullyDone);
            foreach (var task in tab.Tasks)
            {
                if (allTasksComplete)
                    task.UncheckAll();
                else if (!task.IsFullyDone)
                    task.CompleteAll(nowUtc);
                task.SyncGroupAnchor(nowUtc);
            }

            MarkDirtyAndRefresh();
        }

        private void AddTaskToActiveTab()
        {
            if (_locked) return;
            var tab = ActiveTab;
            if (tab == null)
            {
                ScreenNotification.ShowNotification("Please add a tab first",
                    ScreenNotification.NotificationType.Info);
                return;
            }
            var t = new TodoTask { Name = "New task", Order = tab.Tasks.Count };
            tab.Tasks.Add(t);
            _listPanel.AddNewTask(t);
            MarkDirtyAndRefresh();
        }

        private void ShowPresetMenu()
        {
            var tab = ActiveTab;
            if (_locked || tab == null) return;

            var menu = new ContextMenuStrip();
            bool alreadyAdded = TaskPresetService.ContainsPreset(
                tab,
                TaskPresetType.PactSupplyNetworkAgents);
            var psna = menu.AddMenuItem(alreadyAdded
                ? "Pact Supply Network Agents (already added)"
                : "Pact Supply Network Agents");
            psna.Enabled = !alreadyAdded;
            psna.Click += (s, e) => AddPsnaPreset(tab);
            menu.Show(GameService.Input.Mouse.Position);
        }

        private void AddPsnaPreset(TodoTab tab)
        {
            if (_locked ||
                tab == null ||
                TaskPresetService.ContainsPreset(
                    tab,
                    TaskPresetType.PactSupplyNetworkAgents))
                return;

            var preset = TaskPresetService.CreatePsna(tab.Tasks.Count);
            tab.Tasks.Add(preset);
            _activeTabId = tab.Id;
            MarkDirtyAndRefresh();
            _listPanel.ExpandTask(preset);
        }

        private void BeginRenameTab(TodoTab tab, bool isNew = false)
        {
            _renameBox?.Dispose();
            if (_activeTabId != tab.Id)
            {
                _activeTabId = tab.Id;
                RefreshAll();
            }
            _renamingTabId = tab.Id;
            _tabStrip.EditingTabId = tab.Id;
            _renameBox = new TextBox
            {
                Parent = this,
                Height = _sizing.Px(26),
                Font = _sizing.BodyFont,
                // A brand new tab starts empty with its default name as a placeholder,
                // so the first keystroke doesn't need to clear "New tab" first.
                Text = isNew ? "" : tab.Name,
                PlaceholderText = isNew ? tab.Name : null
            };
            RelayoutTabRenameBox();
            void Commit()
            {
                if (_renameBox == null) return;
                if (!string.IsNullOrWhiteSpace(_renameBox.Text)) tab.Name = _renameBox.Text.Trim();
                _renameBox.Dispose();
                _renameBox = null;
                _renamingTabId = null;
                _tabStrip.EditingTabId = null;
                UpdateAddTaskButtonState();
                MarkDirtyAndRefresh();
            }
            _renameBox.EnterPressed += (s, e) => Commit();
            _renameBox.InputFocusChanged += (s, e) => { if (!_renameBox.Focused) Commit(); };
            _renameBox.Focused = true;
        }

        private void ApplySizingAndRelayout()
        {
            ApplySizing();
            RelayoutChildren();
        }

        private void ApplySizing()
        {
            _sizing = new TaskmasterSizing(
                _settings.InterfaceScale.Value,
                _settings.TextScale.Value);

            int compactButtonHeight = _sizing.Px(26);
            int iconButtonWidth = _sizing.Px(30);
            int glyphSize = _sizing.Px(16);
            _hideDoneBtn.Size = new Point(iconButtonWidth, compactButtonHeight);
            _hideDoneBtn.GlyphSize = glyphSize;
            _lockBtn.Size = new Point(iconButtonWidth, compactButtonHeight);
            _lockBtn.GlyphSize = glyphSize;
            _checkAllBtn.Size = new Point(iconButtonWidth, compactButtonHeight);
            _checkAllBtn.GlyphSize = glyphSize;

            _addTaskBtn.Height = compactButtonHeight;
            int addTaskTextWidth = (int)Math.Max(
                GameService.Content.DefaultFont14.MeasureString(_addTaskBtn.Text).Width,
                _sizing.BodyFont.MeasureString(_addTaskBtn.Text).Width);
            _addTaskBtn.Width =
                addTaskTextWidth + _sizing.Px(24);
            _addPresetBtn.Size = new Point(_sizing.Px(28), compactButtonHeight);
            _addPresetBtn.GlyphSize = _sizing.Px(14);

            _tabStrip.Sizing = _sizing;
            _listPanel.Sizing = _sizing;
            _emptyLabel.Height = _sizing.Px(28);
            _emptyLabel.Font = _sizing.HeadingFont;
            if (_renameBox != null)
            {
                _renameBox.Height = compactButtonHeight;
                _renameBox.Font = _sizing.BodyFont;
            }

            int minWidth = _sizing.Px(MinWindowWidth);
            int minHeight = _sizing.Px(MinWindowHeight);
            if (Width < minWidth || Height < minHeight)
                Size = new Point(Math.Max(Width, minWidth), Math.Max(Height, minHeight));
        }

        private void ShowTabMenu(TodoTab tab)
        {
            var menu = new ContextMenuStrip();

            var rename = menu.AddMenuItem("Rename");
            rename.Click += (s, e) => BeginRenameTab(tab);

            var changeColor = menu.AddMenuItem("Change color");
            var colorMenu = new ContextMenuStrip();
            foreach (var preset in TaskmasterTheme.TabAccentPresets)
            {
                var hex = TaskmasterTheme.ToHex(preset.Value);
                var colorItem = colorMenu.AddMenuItem(preset.Name);
                colorItem.CanCheck = true;
                colorItem.Checked = tab.AccentColorHex == hex;
                colorItem.Click += (s, e) =>
                {
                    tab.AccentColorHex = hex;
                    MarkDirtyAndRefresh();
                };
            }
            var defaultColorItem = colorMenu.AddMenuItem("Default");
            defaultColorItem.CanCheck = true;
            defaultColorItem.Checked = string.IsNullOrEmpty(tab.AccentColorHex);
            defaultColorItem.Click += (s, e) =>
            {
                tab.AccentColorHex = null;
                MarkDirtyAndRefresh();
            };
            changeColor.Submenu = colorMenu;

            var export = menu.AddMenuItem("Export to clipboard");
            export.Click += (s, e) =>
            {
                ClipboardUtil.WindowsClipboardService.SetTextAsync(TabShare.Export(tab));
                ScreenNotification.ShowNotification("Tab copied to clipboard");
            };

            var import = menu.AddMenuItem("Import tab from clipboard");
            import.Click += async (s, e) =>
            {
                var text = await ClipboardUtil.WindowsClipboardService.GetTextAsync();
                var result = TabShare.TryImport(text);
                switch (result.Outcome)
                {
                    case TabShareImportOutcome.Success:
                        result.Tab.Order = _store.Tabs.Count;
                        _store.Tabs.Add(result.Tab);
                        _activeTabId = result.Tab.Id;
                        MarkDirtyAndRefresh();
                        ScreenNotification.ShowNotification($"Imported tab \"{result.Tab.Name}\"");
                        break;
                    case TabShareImportOutcome.VersionTooNew:
                        ScreenNotification.ShowNotification("Tab export is from a newer Taskmaster version",
                            ScreenNotification.NotificationType.Error);
                        break;
                    case TabShareImportOutcome.InvalidPresetData:
                        ScreenNotification.ShowNotification(
                            "Tab export contains invalid or duplicate preset data",
                            ScreenNotification.NotificationType.Error);
                        break;
                    default:
                        ScreenNotification.ShowNotification("Not a Taskmaster tab export",
                            ScreenNotification.NotificationType.Error);
                        break;
                }
            };

            var delete = menu.AddMenuItem("Delete tab");
            delete.Click += (s, e) =>
            {
                var confirm = new ContextMenuStrip();
                var yes = confirm.AddMenuItem($"Really delete \"{tab.Name}\" and its {tab.TotalCount} task(s)?");
                yes.Click += (s2, e2) =>
                {
                    if (_activeTabId == tab.Id)
                    {
                        // Select the tab that follows the deleted one (or the one before,
                        // if it was last) instead of always jumping back to the first tab.
                        var ordered = _store.Tabs.OrderBy(t => t.Order).ToList();
                        int idx = ordered.IndexOf(tab);
                        var next = idx + 1 < ordered.Count ? ordered[idx + 1]
                            : idx > 0 ? ordered[idx - 1]
                            : null;
                        _activeTabId = next?.Id;
                    }
                    _store.Tabs.Remove(tab);
                    MarkDirtyAndRefresh();
                };
                confirm.Show(GameService.Input.Mouse.Position);
            };

            var deleteOthers = menu.AddMenuItem("Delete other tabs");
            deleteOthers.Click += (s, e) =>
            {
                int othersCount = _store.Tabs.Count - 1;
                if (othersCount <= 0) return;
                var confirm = new ContextMenuStrip();
                var yes = confirm.AddMenuItem($"Really delete the other {othersCount} tab(s)?");
                yes.Click += (s2, e2) =>
                {
                    _store.Tabs.RemoveAll(t => t.Id != tab.Id);
                    _activeTabId = tab.Id;
                    MarkDirtyAndRefresh();
                };
                confirm.Show(GameService.Input.Mouse.Position);
            };

            menu.Show(GameService.Input.Mouse.Position);
        }

        private void ShowTaskMenu(TodoTask task, TodoTask parent)
        {
            var tab = ActiveTab;
            if (tab == null) return;
            var menu = new ContextMenuStrip();

            if (parent != null)
            {
                var visibleSubtasks = parent.Subtasks
                    .Where(candidate =>
                        !_hideDone ||
                        !candidate.IsFullyDone ||
                        candidate == task)
                    .OrderBy(candidate => candidate.Order)
                    .ToList();
                int subtaskIndex = visibleSubtasks.IndexOf(task);
                if (subtaskIndex > 0)
                {
                    var moveSubtaskUp = menu.AddMenuItem("Move up");
                    moveSubtaskUp.Click += (s, e) => ReorderSubtask(parent, task, () =>
                        TaskOrdering.MoveByVisible(
                            parent.Subtasks,
                            task,
                            -1,
                            candidate => !_hideDone || !candidate.IsFullyDone));

                    var moveSubtaskToTop = menu.AddMenuItem("Move to top");
                    moveSubtaskToTop.Click += (s, e) => ReorderSubtask(parent, task, () =>
                        TaskOrdering.MoveToStart(parent.Subtasks, task));
                }
                if (subtaskIndex >= 0 && subtaskIndex < visibleSubtasks.Count - 1)
                {
                    var moveSubtaskDown = menu.AddMenuItem("Move down");
                    moveSubtaskDown.Click += (s, e) => ReorderSubtask(parent, task, () =>
                        TaskOrdering.MoveByVisible(
                            parent.Subtasks,
                            task,
                            1,
                            candidate => !_hideDone || !candidate.IsFullyDone));

                    var moveSubtaskToBottom = menu.AddMenuItem("Move to bottom");
                    moveSubtaskToBottom.Click += (s, e) => ReorderSubtask(parent, task, () =>
                        TaskOrdering.MoveToEnd(parent.Subtasks, task));
                }

                var deleteSubtask = menu.AddMenuItem("Delete subtask");
                deleteSubtask.Click += (s, e) => _listPanel.DeleteSubtask(parent, task);
                menu.Show(GameService.Input.Mouse.Position);
                return;
            }

            var selectedTasks = _listPanel.GetSelectedTasks();
            var visibleTasks = tab.Tasks
                .Where(candidate =>
                    !_hideDone ||
                    !candidate.IsFullyDone ||
                    candidate == task)
                .OrderBy(candidate => candidate.Order)
                .ToList();
            int taskIndex = visibleTasks.IndexOf(task);
            if (!task.IsManagedPresetParent)
            {
                var edit = menu.AddMenuItem("Edit");
                edit.Click += (s, e) => _listPanel.BeginEdit(task);

                var duplicate = menu.AddMenuItem("Duplicate");
                duplicate.Click += (s, e) =>
                {
                    var json = TabShare.Export(new TodoTab { Name = "x", Tasks = { task } });
                    var copy = TabShare.TryImport(json).Tab.Tasks[0];
                    copy.Name = task.Name + " (copy)";
                    copy.Order = task.Order + 1;
                    tab.Tasks.Insert(Math.Min(tab.Tasks.IndexOf(task) + 1, tab.Tasks.Count), copy);
                    _listPanel.ClearSelection();
                    MarkDirtyAndRefresh();
                };
            }

            if (taskIndex > 0)
            {
                var moveUp = menu.AddMenuItem("Move up");
                moveUp.Click += (s, e) => MoveTask(tab, task, -1);
                var moveToTop = menu.AddMenuItem("Move to top");
                moveToTop.Click += (s, e) => MoveTaskToEdge(tab, task, toStart: true);
            }
            if (taskIndex >= 0 && taskIndex < visibleTasks.Count - 1)
            {
                var moveDown = menu.AddMenuItem("Move down");
                moveDown.Click += (s, e) => MoveTask(tab, task, +1);
                var moveToBottom = menu.AddMenuItem("Move to bottom");
                moveToBottom.Click += (s, e) => MoveTaskToEdge(tab, task, toStart: false);
            }

            var tasksToMove = selectedTasks.Count > 1
                ? selectedTasks
                : new List<TodoTask> { task };
            var otherTabs = _store.Tabs
                .Where(candidate =>
                    candidate.Id != tab.Id &&
                    TaskPresetService.CanMoveTo(tasksToMove, candidate))
                .OrderBy(candidate => candidate.Order)
                .ToList();
            if (otherTabs.Count > 0)
            {
                var moveToLabel = tasksToMove.Count > 1
                    ? $"Move selected ({tasksToMove.Count}) to"
                    : "Move to";
                var moveTo = menu.AddMenuItem(moveToLabel);
                var moveMenu = new ContextMenuStrip();
                foreach (var other in otherTabs)
                {
                    var captured = other;
                    var move = moveMenu.AddMenuItem(other.Name);
                    move.Click += (s, e) => MoveTasksToTab(tab, captured, tasksToMove);
                }
                moveTo.Submenu = moveMenu;
            }

            var delete = menu.AddMenuItem(
                task.IsManagedPresetParent ? "Remove preset" : "Delete");
            delete.Click += (s, e) =>
            {
                tab.Tasks.Remove(task);
                NormalizeTaskOrder(tab);
                _listPanel.ClearSelection();
                MarkDirtyAndRefresh();
            };

            if (selectedTasks.Count > 1)
            {
                var deleteSelected = menu.AddMenuItem($"Delete selected ({selectedTasks.Count})");
                deleteSelected.Click += (s, e) =>
                {
                    var selectedIds = selectedTasks.Select(selected => selected.Id).ToList();
                    tab.Tasks.RemoveAll(candidate => selectedIds.Contains(candidate.Id));
                    NormalizeTaskOrder(tab);
                    _listPanel.ClearSelection();
                    MarkDirtyAndRefresh();
                };
            }

            menu.Show(GameService.Input.Mouse.Position);
        }

        private void MoveTasksToTab(TodoTab source, TodoTab destination, IReadOnlyList<TodoTask> tasks)
        {
            var orderedTasks = tasks
                .Where(source.Tasks.Contains)
                .OrderBy(candidate => candidate.Order)
                .ToList();
            if (orderedTasks.Count == 0) return;

            foreach (var task in orderedTasks)
                source.Tasks.Remove(task);
            NormalizeTaskOrder(source);
            NormalizeTaskOrder(destination);

            int nextOrder = destination.Tasks.Count;
            foreach (var task in orderedTasks)
            {
                task.Order = nextOrder++;
                destination.Tasks.Add(task);
            }

            _listPanel.ClearSelection();
            MarkDirtyAndRefresh();
        }

        private void MoveTask(TodoTab tab, TodoTask task, int delta)
        {
            _listPanel.PreserveScrollPosition();
            if (!TaskOrdering.MoveByVisible(
                    tab.Tasks,
                    task,
                    delta,
                    candidate => !_hideDone || !candidate.IsFullyDone))
                return;
            MarkDirtyAndRefresh();
        }

        private void MoveTaskToEdge(TodoTab tab, TodoTask task, bool toStart)
        {
            _listPanel.PreserveScrollPosition();
            bool moved = toStart
                ? TaskOrdering.MoveToStart(tab.Tasks, task)
                : TaskOrdering.MoveToEnd(tab.Tasks, task);
            if (!moved) return;
            MarkDirtyAndRefresh();
        }

        private void ReorderSubtask(TodoTask parent, TodoTask subtask, Func<bool> reorder)
        {
            _listPanel.PreserveScrollPosition();
            if (!reorder()) return;
            MarkDirtyAndRefresh();
        }

        private static void NormalizeTaskOrder(TodoTab tab) =>
            TaskOrdering.Normalize(tab.Tasks);

        protected override void OnMouseEntered(Blish_HUD.Input.MouseEventArgs e)
        {
            base.OnMouseEntered(e);
            Opacity = 1f;
        }

        protected override void OnMouseLeft(Blish_HUD.Input.MouseEventArgs e)
        {
            base.OnMouseLeft(e);
            Opacity = _settings.UnfocusedOpacity.Value;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _applyUnfocusedOpacityAtUtc = DateTime.UtcNow + WindowFadeSettleDelay;
            OnMinuteTick(DateTime.UtcNow);
        }

        public override void UpdateContainer(GameTime gameTime)
        {
            base.UpdateContainer(gameTime);
            if (!_applyUnfocusedOpacityAtUtc.HasValue ||
                DateTime.UtcNow < _applyUnfocusedOpacityAtUtc.Value)
                return;

            _applyUnfocusedOpacityAtUtc = null;
            var windowBounds = new Rectangle(Left, Top, Width, Height);
            Opacity = windowBounds.Contains(GameService.Input.Mouse.Position)
                ? 1f
                : _settings.UnfocusedOpacity.Value;
        }

        public override void Hide()
        {
            _applyUnfocusedOpacityAtUtc = null;
            base.Hide();
        }

        protected override void DisposeControl()
        {
            _renameBox?.Dispose();
            base.DisposeControl();
        }
    }
}
