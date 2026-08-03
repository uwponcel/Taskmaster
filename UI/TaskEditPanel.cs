using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Taskmaster.Models;
using Taskmaster.Services;
using Taskmaster.UI.Controls;

namespace Taskmaster.UI
{
    /// <summary>Compact inline editor for creating and updating a task.</summary>
    public class TaskEditPanel : Panel
    {
        public sealed class Draft
        {
            public string Name;
            public ResetScheduleType Schedule;
            public string LocalTime;
            public string Duration;
            public string Count;
            public string Clipboard;
            public string Notes;
            public string PendingSubtask;
            public List<TodoTask> Subtasks;
        }

        private sealed class SubtaskEditorRow
        {
            public TodoTask Subtask;
            public TextBox NameBox;
            public TextBox ClipboardBox;
            public Checkbox OptionalCheckbox;
            public IconButton DeleteButton;
        }

        private static readonly Dictionary<ResetScheduleType, string> ScheduleNames =
            new Dictionary<ResetScheduleType, string>
            {
                { ResetScheduleType.Never, "Never resets" },
                { ResetScheduleType.DailyServer, "Daily server reset" },
                { ResetScheduleType.WeeklyServer, "Weekly server reset" },
                { ResetScheduleType.MapBonus, "Map bonus rewards reset" },
                { ResetScheduleType.WvwEu, "EU WvW reset" },
                { ResetScheduleType.WvwNa, "NA WvW reset" },
                { ResetScheduleType.Psna, "Pact Supply Network Agent" },
                { ResetScheduleType.LocalTime, "Local time" },
                { ResetScheduleType.Duration, "Duration" }
            };

        private readonly TodoTask _task;
        private readonly bool _isNew;
        private readonly TaskmasterSizing _sizing;
        private readonly List<TodoTask> _workingSubtasks;
        private readonly List<SubtaskEditorRow> _subtaskRows = new List<SubtaskEditorRow>();

        private readonly Panel _topBorder;
        private readonly Label _detailsHeading;
        private readonly Label _nameLabel;
        private readonly TextBox _nameBox;
        private readonly Label _scheduleLabel;
        private readonly Dropdown _scheduleDropdown;
        private readonly Label _localTimeLabel;
        private readonly TextBox _localTimeBox;
        private readonly Label _durationLabel;
        private readonly TextBox _durationBox;
        private readonly Label _countLabel;
        private readonly TextBox _countBox;
        private readonly Label _clipboardLabel;
        private readonly TextBox _clipboardBox;
        private readonly Label _notesLabel;
        private readonly TextBox _notesBox;
        private readonly Panel _subtasksDivider;
        private readonly Label _subtasksHeading;
        private readonly Label _subtaskNameHeader;
        private readonly Label _subtaskClipboardHeader;
        private readonly Label _subtaskOptionalHeader;
        private readonly Panel _subtaskPanel;
        private readonly Label _emptySubtasksLabel;
        private readonly TextBox _newSubtaskBox;
        private readonly StandardButton _addSubtaskButton;
        private readonly Label _validationLabel;
        private readonly Panel _footerDivider;
        private readonly StandardButton _cancelButton;
        private readonly StandardButton _saveButton;

        private bool _isConstructed;

        public event Action Saved;
        public event Action Cancelled;
        public event Action ContentHeightChanging;
        public Guid TaskId => _task.Id;

        public TaskEditPanel(TodoTask task, bool isNew, TaskmasterSizing sizing, Draft draft = null)
        {
            _task = task;
            _isNew = isNew;
            _sizing = sizing ?? new TaskmasterSizing(1f, 1f);
            _workingSubtasks = (draft?.Subtasks ?? task.Subtasks)
                .OrderBy(subtask => subtask.Order)
                .Select(CloneForEditing)
                .ToList();
            TaskOrdering.Normalize(_workingSubtasks);

            BackgroundColor = TaskmasterTheme.EditorFill;

            _topBorder = new Panel
            {
                Parent = this,
                Height = 1,
                BackgroundColor = TaskmasterTheme.EditorBorder
            };
            _detailsHeading = CreateLabel(
                isNew ? "New task" : "Edit task",
                _sizing.HeadingFont,
                TaskmasterTheme.CreamWhite);
            _nameLabel = CreateFieldLabel("Task name");
            _nameBox = CreateTextBox(draft?.Name ?? (isNew ? "" : task.Name));
            if (isNew) _nameBox.PlaceholderText = task.Name;

            _scheduleLabel = CreateFieldLabel("Reset schedule");
            _scheduleDropdown = new Dropdown
            {
                Parent = this,
                Height = FieldHeight
            };
            var selectedSchedule = draft?.Schedule ?? task.Schedule;
            foreach (var schedule in ScheduleNames)
            {
                if (schedule.Key != ResetScheduleType.Psna ||
                    selectedSchedule == ResetScheduleType.Psna)
                    _scheduleDropdown.Items.Add(schedule.Value);
            }
            _scheduleDropdown.SelectedItem = ScheduleNames[selectedSchedule];

            var nowLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.Local);
            _localTimeLabel = CreateFieldLabel("Local time");
            _localTimeBox = CreateTextBox(
                draft?.LocalTime ?? (task.LocalResetTime.HasValue
                    ? $"{task.LocalResetTime.Value.Hours:00}:{task.LocalResetTime.Value.Minutes:00}"
                    : $"{nowLocal.Hour:00}:{nowLocal.Minute:00}"));
            _localTimeBox.PlaceholderText = "19:30";

            _durationLabel = CreateFieldLabel("Cooldown");
            _durationBox = CreateTextBox(
                draft?.Duration ??
                (task.ResetDuration.HasValue ? task.ResetDuration.Value.ToString() : "1:00:00"));
            _durationBox.PlaceholderText = "1:00:00";

            _countLabel = CreateFieldLabel("Target count");
            _countBox = CreateTextBox(draft?.Count ?? task.TargetCount.ToString());
            _countBox.PlaceholderText = "1";

            _clipboardLabel = CreateFieldLabel("Clipboard");
            _clipboardBox = CreateTextBox(draft?.Clipboard ?? task.ClipboardContent ?? "");
            _clipboardBox.PlaceholderText = "Waypoint, chat code, or text to copy";

            _notesLabel = CreateFieldLabel("Notes");
            _notesBox = CreateTextBox(draft?.Notes ?? task.Notes ?? "");
            _notesBox.PlaceholderText = "Shown as a tooltip on the task";

            _subtasksDivider = new Panel
            {
                Parent = this,
                Height = 1,
                BackgroundColor = TaskmasterTheme.SubtleBorder
            };
            _subtasksHeading = CreateLabel("Subtasks", _sizing.HeadingFont, TaskmasterTheme.CreamWhite);
            _subtaskNameHeader = CreateColumnHeader("Name");
            _subtaskClipboardHeader = CreateColumnHeader("Clipboard");
            _subtaskOptionalHeader = CreateColumnHeader("Optional");
            _subtaskOptionalHeader.HorizontalAlignment = HorizontalAlignment.Center;

            _subtaskPanel = new Panel { Parent = this };
            _emptySubtasksLabel = CreateLabel(
                "No subtasks yet",
                _sizing.BodyFont,
                TaskmasterTheme.DimText);

            _newSubtaskBox = CreateTextBox(draft?.PendingSubtask ?? "");
            _newSubtaskBox.PlaceholderText = "Subtask name";
            _addSubtaskButton = new StandardButton
            {
                Parent = this,
                Text = "Add subtask"
            };

            _validationLabel = CreateLabel("", _sizing.SmallFont, TaskmasterTheme.Danger);
            _validationLabel.Visible = false;

            _footerDivider = new Panel
            {
                Parent = this,
                Height = 1,
                BackgroundColor = TaskmasterTheme.SubtleBorder
            };
            _cancelButton = new StandardButton
            {
                Parent = this,
                Text = "Cancel"
            };
            _saveButton = new StandardButton
            {
                Parent = this,
                Text = isNew ? "Add task" : "Save changes"
            };

            _scheduleDropdown.ValueChanged += (s, e) =>
            {
                ClearValidation();
                ContentHeightChanging?.Invoke();
                Relayout();
            };
            _newSubtaskBox.EnterPressed += (s, e) => AddPendingSubtask();
            _addSubtaskButton.Click += (s, e) => AddPendingSubtask();
            _cancelButton.Click += (s, e) => Cancelled?.Invoke();
            _saveButton.Click += (s, e) => Apply();

            foreach (var box in new[]
            {
                _nameBox,
                _localTimeBox,
                _durationBox,
                _countBox,
                _clipboardBox,
                _notesBox,
                _newSubtaskBox
            })
                box.TextChanged += (s, e) => ClearValidation();

            RebuildSubtaskList();
            _isConstructed = true;
            Relayout();

            if (isNew) _nameBox.Focused = true;
        }

        public Draft CaptureDraft() =>
            new Draft
            {
                Name = _nameBox.Text,
                Schedule = SelectedSchedule,
                LocalTime = _localTimeBox.Text,
                Duration = _durationBox.Text,
                Count = _countBox.Text,
                Clipboard = _clipboardBox.Text,
                Notes = _notesBox.Text,
                PendingSubtask = _newSubtaskBox.Text,
                Subtasks = _workingSubtasks.Select(CloneForEditing).ToList()
            };

        private int PanelPadding => _sizing.Px(12);
        private int ScrollbarGutter => _sizing.Px(20);
        private int FieldHeight => _sizing.Px(26);
        private int FieldLabelHeight => _sizing.Px(18);
        private int RowGap => _sizing.Px(10);
        private int SectionGap => _sizing.Px(14);
        private int SubtaskRowHeight => _sizing.Px(30);
        private int FooterHeight => _sizing.Px(30);

        protected override void OnResized(ResizedEventArgs e)
        {
            base.OnResized(e);
            if (_isConstructed) Relayout();
        }

        private Label CreateLabel(string text, MonoGame.Extended.BitmapFonts.BitmapFont font, Color color)
        {
            return new Label
            {
                Parent = this,
                Text = text,
                TextColor = color,
                Font = font
            };
        }

        private Label CreateFieldLabel(string text) =>
            CreateLabel(text, _sizing.SmallFont, TaskmasterTheme.MutedCream);

        private Label CreateColumnHeader(string text) =>
            CreateLabel(text, _sizing.SmallFont, TaskmasterTheme.DimText);

        private TextBox CreateTextBox(string text)
        {
            return new TextBox
            {
                Parent = this,
                Height = FieldHeight,
                Text = text,
                Font = _sizing.BodyFont
            };
        }

        private ResetScheduleType SelectedSchedule =>
            ScheduleNames.First(kv => kv.Value == _scheduleDropdown.SelectedItem).Key;

        private void Relayout()
        {
            if (!_isConstructed) return;

            int innerLeft = PanelPadding;
            int innerWidth = Math.Max(
                _sizing.Px(320),
                Width - PanelPadding * 2 - ScrollbarGutter);
            int y = PanelPadding;

            SetBounds(_topBorder, 0, 0, Width, 1);
            SetBounds(_detailsHeading, innerLeft, y, innerWidth, _sizing.Px(22));
            y += _sizing.Px(28);

            LayoutField(_nameLabel, _nameBox, innerLeft, y, innerWidth);
            y += FieldLabelHeight + FieldHeight + RowGap;

            bool showLocalTime = SelectedSchedule == ResetScheduleType.LocalTime;
            bool showDuration = SelectedSchedule == ResetScheduleType.Duration;
            bool showScheduleDetail = showLocalTime || showDuration;
            int fieldGap = _sizing.Px(12);
            int scheduleWidth = Math.Min(
                _sizing.Px(360),
                Math.Max(_sizing.Px(240), (int)(innerWidth * 0.58f)));
            int detailWidth = Math.Max(
                _sizing.Px(110),
                innerWidth - scheduleWidth - fieldGap);

            LayoutField(_scheduleLabel, _scheduleDropdown, innerLeft, y, scheduleWidth);
            _localTimeLabel.Visible = showLocalTime;
            _localTimeBox.Visible = showLocalTime;
            _durationLabel.Visible = showDuration;
            _durationBox.Visible = showDuration;
            if (showLocalTime)
                LayoutField(
                    _localTimeLabel,
                    _localTimeBox,
                    innerLeft + scheduleWidth + fieldGap,
                    y,
                    detailWidth);
            if (showDuration)
                LayoutField(
                    _durationLabel,
                    _durationBox,
                    innerLeft + scheduleWidth + fieldGap,
                    y,
                    detailWidth);
            y += FieldLabelHeight + FieldHeight + RowGap;

            bool showCount = _workingSubtasks.Count == 0;
            _countLabel.Visible = showCount;
            _countBox.Visible = showCount;
            int countWidth = showCount ? _sizing.Px(92) : 0;
            int clipboardLeft = showCount ? innerLeft + countWidth + fieldGap : innerLeft;
            int clipboardWidth = showCount
                ? innerWidth - countWidth - fieldGap
                : innerWidth;
            if (showCount)
                LayoutField(_countLabel, _countBox, innerLeft, y, countWidth);
            LayoutField(_clipboardLabel, _clipboardBox, clipboardLeft, y, clipboardWidth);
            y += FieldLabelHeight + FieldHeight + RowGap;

            LayoutField(_notesLabel, _notesBox, innerLeft, y, innerWidth);
            y += FieldLabelHeight + FieldHeight + SectionGap;

            SetBounds(_subtasksDivider, innerLeft, y, innerWidth, 1);
            y += SectionGap;
            SetBounds(_subtasksHeading, innerLeft, y, innerWidth, _sizing.Px(22));
            y += _sizing.Px(28);

            int columnGap = _sizing.Px(6);
            int optionalWidth = _sizing.Px(72);
            int deleteWidth = _sizing.Px(28);
            int flexibleWidth = Math.Max(
                _sizing.Px(220),
                innerWidth - optionalWidth - deleteWidth - columnGap * 3);
            int nameWidth = Math.Max(_sizing.Px(110), (int)(flexibleWidth * 0.52f));
            int subtaskClipboardWidth = flexibleWidth - nameWidth;
            int clipboardX = innerLeft + nameWidth + columnGap;
            int optionalX = clipboardX + subtaskClipboardWidth + columnGap;
            bool showColumnHeaders = _subtaskRows.Count > 0;
            _subtaskNameHeader.Visible = showColumnHeaders;
            _subtaskClipboardHeader.Visible = showColumnHeaders;
            _subtaskOptionalHeader.Visible = showColumnHeaders;
            if (showColumnHeaders)
            {
                SetBounds(_subtaskNameHeader, innerLeft, y, nameWidth, FieldLabelHeight);
                SetBounds(
                    _subtaskClipboardHeader,
                    clipboardX,
                    y,
                    subtaskClipboardWidth,
                    FieldLabelHeight);
                SetBounds(
                    _subtaskOptionalHeader,
                    optionalX,
                    y,
                    optionalWidth,
                    FieldLabelHeight);
                y += FieldLabelHeight;
            }

            _subtaskPanel.Location = new Point(innerLeft, y);
            _subtaskPanel.Size = new Point(
                innerWidth,
                _subtaskRows.Count * SubtaskRowHeight);
            for (int index = 0; index < _subtaskRows.Count; index++)
            {
                var row = _subtaskRows[index];
                int rowY = index * SubtaskRowHeight;
                SetBounds(row.NameBox, 0, rowY, nameWidth, FieldHeight);
                SetBounds(
                    row.ClipboardBox,
                    nameWidth + columnGap,
                    rowY,
                    subtaskClipboardWidth,
                    FieldHeight);
                SetBounds(
                    row.OptionalCheckbox,
                    nameWidth + columnGap + subtaskClipboardWidth + columnGap +
                    (optionalWidth - _sizing.Px(24)) / 2,
                    rowY,
                    _sizing.Px(24),
                    FieldHeight);
                SetBounds(
                    row.DeleteButton,
                    nameWidth + columnGap + subtaskClipboardWidth + columnGap +
                    optionalWidth + columnGap,
                    rowY,
                    deleteWidth,
                    FieldHeight);
            }
            y += _subtaskPanel.Height;

            _emptySubtasksLabel.Visible = _subtaskRows.Count == 0;
            if (_emptySubtasksLabel.Visible)
            {
                SetBounds(
                    _emptySubtasksLabel,
                    innerLeft,
                    y,
                    innerWidth,
                    _sizing.Px(22));
                y += _sizing.Px(26);
            }

            int addButtonWidth = _sizing.Px(104);
            SetBounds(
                _newSubtaskBox,
                innerLeft,
                y,
                innerWidth - addButtonWidth - columnGap,
                FieldHeight);
            SetBounds(
                _addSubtaskButton,
                innerLeft + innerWidth - addButtonWidth,
                y,
                addButtonWidth,
                FieldHeight);
            y += FieldHeight + RowGap;

            if (_validationLabel.Visible)
            {
                SetBounds(
                    _validationLabel,
                    innerLeft,
                    y,
                    innerWidth,
                    _sizing.Px(22));
                y += _sizing.Px(26);
            }

            SetBounds(_footerDivider, innerLeft, y, innerWidth, 1);
            y += SectionGap;

            int cancelWidth = _sizing.Px(84);
            int saveWidth = _sizing.Px(_isNew ? 92 : 112);
            SetBounds(
                _cancelButton,
                innerLeft + innerWidth - saveWidth - columnGap - cancelWidth,
                y,
                cancelWidth,
                FooterHeight);
            SetBounds(
                _saveButton,
                innerLeft + innerWidth - saveWidth,
                y,
                saveWidth,
                FooterHeight);
            y += FooterHeight + PanelPadding;

            if (Height != y) Height = y;
        }

        private void LayoutField(Label label, Control field, int left, int top, int width)
        {
            SetBounds(label, left, top, width, FieldLabelHeight);
            SetBounds(field, left, top + FieldLabelHeight, width, FieldHeight);
        }

        private static void SetBounds(Control control, int left, int top, int width, int height)
        {
            control.Location = new Point(left, top);
            control.Size = new Point(Math.Max(1, width), Math.Max(1, height));
        }

        private void AddPendingSubtask()
        {
            if (string.IsNullOrWhiteSpace(_newSubtaskBox.Text))
            {
                ShowValidation("Enter a subtask name before adding it.", _newSubtaskBox);
                return;
            }

            ContentHeightChanging?.Invoke();
            ClearValidation();
            _workingSubtasks.Add(new TodoTask
            {
                Name = _newSubtaskBox.Text.Trim(),
                Order = _workingSubtasks.Count,
                Schedule = _task.Schedule
            });
            _newSubtaskBox.Text = "";
            RebuildSubtaskList();
            _newSubtaskBox.Focused = true;
        }

        private void RebuildSubtaskList()
        {
            foreach (var child in _subtaskPanel.Children.ToList()) child.Dispose();
            _subtaskRows.Clear();

            foreach (var subtask in _workingSubtasks.ToList())
            {
                var nameBox = new TextBox
                {
                    Parent = _subtaskPanel,
                    Height = FieldHeight,
                    Text = subtask.Name,
                    Font = _sizing.BodyFont,
                    PlaceholderText = "Subtask name"
                };
                var clipboardBox = new TextBox
                {
                    Parent = _subtaskPanel,
                    Height = FieldHeight,
                    Text = subtask.ClipboardContent ?? "",
                    Font = _sizing.BodyFont,
                    PlaceholderText = "Waypoint or text"
                };
                var optionalCheckbox = new Checkbox
                {
                    Parent = _subtaskPanel,
                    Height = FieldHeight,
                    Checked = subtask.IsOptional,
                    BasicTooltipText = "Optional subtasks do not affect parent completion"
                };
                var deleteButton = new IconButton(
                    TaskmasterIcons.Cancel,
                    TaskmasterTheme.IconGlyph)
                {
                    Parent = _subtaskPanel,
                    Height = FieldHeight,
                    GlyphSize = _sizing.Px(17),
                    BasicTooltipText = "Delete subtask"
                };

                var captured = subtask;
                nameBox.TextChanged += (s, e) =>
                {
                    captured.Name = nameBox.Text;
                    ClearValidation();
                };
                clipboardBox.TextChanged += (s, e) =>
                {
                    captured.ClipboardContent = clipboardBox.Text;
                    ClearValidation();
                };
                optionalCheckbox.CheckedChanged += (s, e) => captured.IsOptional = e.Checked;
                deleteButton.Click += (s, e) =>
                {
                    ContentHeightChanging?.Invoke();
                    _workingSubtasks.Remove(captured);
                    ClearValidation();
                    RebuildSubtaskList();
                };

                _subtaskRows.Add(new SubtaskEditorRow
                {
                    Subtask = subtask,
                    NameBox = nameBox,
                    ClipboardBox = clipboardBox,
                    OptionalCheckbox = optionalCheckbox,
                    DeleteButton = deleteButton
                });
            }

            Relayout();
        }

        private void ShowValidation(string message, TextBox focus)
        {
            bool changedHeight = !_validationLabel.Visible;
            _validationLabel.Text = message;
            _validationLabel.Visible = true;
            if (changedHeight) ContentHeightChanging?.Invoke();
            Relayout();
            if (focus != null) focus.Focused = true;
        }

        private void ClearValidation()
        {
            if (!_validationLabel.Visible) return;
            ContentHeightChanging?.Invoke();
            _validationLabel.Visible = false;
            _validationLabel.Text = "";
            Relayout();
        }

        public void Apply()
        {
            string validationMessage = TaskEditValidation.Validate(
                _nameBox.Text,
                SelectedSchedule,
                _localTimeBox.Text,
                _durationBox.Text,
                _countBox.Text,
                _workingSubtasks.Count > 0,
                _workingSubtasks.Select(subtask => subtask.Name));
            if (validationMessage != null)
            {
                ShowValidation(validationMessage, FindInvalidField());
                return;
            }

            bool wasDone = _task.IsDone;
            bool hadSubtasks = _task.HasSubtasks;
            bool hadRequiredSubtasks = _task.HasRequiredSubtasks;
            _task.Name = _nameBox.Text.Trim();
            _task.Schedule = SelectedSchedule;

            if (_task.Schedule == ResetScheduleType.LocalTime)
            {
                TimeSpan.TryParse(_localTimeBox.Text, out var localAt);
                _task.LocalResetTime = localAt;
            }

            if (_task.Schedule == ResetScheduleType.Duration)
            {
                TimeSpan.TryParse(_durationBox.Text, out var duration);
                _task.ResetDuration = duration;
            }
            _task.EnsureDurationAnchor(DateTime.UtcNow);

            if (_workingSubtasks.Count == 0)
            {
                int.TryParse(_countBox.Text, out var count);
                _task.TargetCount = count;
            }

            _task.ClipboardContent = string.IsNullOrWhiteSpace(_clipboardBox.Text)
                ? null
                : _clipboardBox.Text.Trim();
            _task.Notes = string.IsNullOrWhiteSpace(_notesBox.Text)
                ? null
                : _notesBox.Text.Trim();

            _task.Subtasks = _workingSubtasks.ToList();
            TaskOrdering.Normalize(_task.Subtasks);
            foreach (var subtask in _task.Subtasks)
            {
                subtask.Name = subtask.Name.Trim();
                subtask.ClipboardContent = string.IsNullOrWhiteSpace(subtask.ClipboardContent)
                    ? null
                    : subtask.ClipboardContent.Trim();
                subtask.Schedule = _task.Schedule;
                subtask.LocalResetTime = _task.LocalResetTime;
                subtask.ResetDuration = _task.ResetDuration;
            }
            _task.ReconcileSubtaskStructure(
                wasDone,
                hadSubtasks,
                hadRequiredSubtasks,
                DateTime.UtcNow);
            if (_task.CurrentCount > _task.TargetCount) _task.CurrentCount = _task.TargetCount;

            Saved?.Invoke();
        }

        private TextBox FindInvalidField()
        {
            if (string.IsNullOrWhiteSpace(_nameBox.Text)) return _nameBox;
            if (SelectedSchedule == ResetScheduleType.LocalTime &&
                (!TimeSpan.TryParse(_localTimeBox.Text, out var localAt) ||
                 localAt < TimeSpan.Zero ||
                 localAt >= TimeSpan.FromDays(1)))
                return _localTimeBox;
            if (SelectedSchedule == ResetScheduleType.Duration &&
                (!TimeSpan.TryParse(_durationBox.Text, out var duration) ||
                 duration <= TimeSpan.Zero))
                return _durationBox;
            if (_workingSubtasks.Count == 0 &&
                (!int.TryParse(_countBox.Text, out var count) || count < 1 || count > 999))
                return _countBox;
            return _subtaskRows.FirstOrDefault(row => string.IsNullOrWhiteSpace(row.Subtask.Name))
                ?.NameBox;
        }

        private static TodoTask CloneForEditing(TodoTask source)
        {
            var clone = new TodoTask
            {
                Id = source.Id,
                Name = source.Name,
                Order = source.Order,
                Schedule = source.Schedule,
                LocalResetTime = source.LocalResetTime,
                ResetDuration = source.ResetDuration,
                ClipboardContent = source.ClipboardContent,
                Notes = source.Notes,
                TargetCount = source.TargetCount,
                CurrentCount = source.CurrentCount,
                LastCompletedUtc = source.LastCompletedUtc,
                LastActivityUtc = source.LastActivityUtc,
                IsOptional = source.IsOptional
            };
            clone.Subtasks = source.Subtasks?.Select(CloneForEditing).ToList() ?? new List<TodoTask>();
            return clone;
        }
    }
}
