using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace Taskmaster.Models
{
    public class TodoTask
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Name { get; set; } = "";
        public int Order { get; set; }
        public ResetScheduleType Schedule { get; set; } = ResetScheduleType.DailyServer;
        public TaskPresetType PresetType { get; set; }
        public TaskPresetSlot PresetSlot { get; set; }

        /// <summary>LocalTime schedule only: local wall-clock time of day the task resets.</summary>
        public TimeSpan? LocalResetTime { get; set; }

        /// <summary>Duration schedule only: cooldown since the last progress (any increment,
        /// not just full completion) before the task resets.</summary>
        public TimeSpan? ResetDuration { get; set; }

        public string ClipboardContent { get; set; }
        public string Notes { get; set; }

        public int TargetCount { get; set; } = 1;
        public int CurrentCount { get; set; }

        /// <summary>Stamped when the task reaches done. The ONLY persisted reset anchor.</summary>
        public DateTime? LastCompletedUtc { get; set; }

        /// <summary>Stamped on any progress; lets boundary resets clear partial counter progress.</summary>
        public DateTime? LastActivityUtc { get; set; }

        /// <summary>Subtasks only: completion does not contribute to the parent.</summary>
        public bool IsOptional { get; set; }

        public List<TodoTask> Subtasks { get; set; } = new List<TodoTask>();

        [JsonIgnore]
        public bool HasSubtasks => Subtasks != null && Subtasks.Count > 0;

        [JsonIgnore]
        public bool HasRequiredSubtasks =>
            HasSubtasks && Subtasks.Any(s => !s.IsOptional);

        [JsonIgnore]
        public bool IsManagedPreset => PresetType != TaskPresetType.None;

        [JsonIgnore]
        public bool IsManagedPresetParent =>
            IsManagedPreset && PresetSlot == TaskPresetSlot.None;

        [JsonIgnore]
        public bool IsManagedPresetChild =>
            IsManagedPreset && PresetSlot != TaskPresetSlot.None;

        [JsonIgnore]
        public bool IsDone => HasSubtasks
            ? HasRequiredSubtasks
                ? Subtasks.Where(s => !s.IsOptional).All(s => s.IsDone)
                : CurrentCount >= TargetCount
            : CurrentCount >= TargetCount;

        [JsonIgnore]
        public bool IsFullyDone => HasSubtasks
            ? (!HasRequiredSubtasks ? CurrentCount >= TargetCount : true)
              && Subtasks.All(s => s.IsFullyDone)
            : CurrentCount >= TargetCount;

        /// <summary>
        /// One click: +1 on a counter, complete a plain task or all-optional parent,
        /// and complete-all on a parent that has required subtasks.
        /// </summary>
        public void Increment(DateTime nowUtc)
        {
            if (HasRequiredSubtasks) { CompleteAll(nowUtc); return; }
            if (CurrentCount >= TargetCount) return;
            CurrentCount++;
            LastActivityUtc = nowUtc;
            if (CurrentCount >= TargetCount) LastCompletedUtc = nowUtc;
        }

        /// <summary>
        /// One uncheck: -1 on a counter, clear a plain task or all-optional parent,
        /// and uncheck-all on a parent that has required subtasks.
        /// </summary>
        public void Decrement()
        {
            if (HasRequiredSubtasks) { UncheckAll(); return; }
            if (CurrentCount <= 0) return;
            CurrentCount--;
            if (CurrentCount < TargetCount) LastCompletedUtc = null;
        }

        public void CompleteAll(DateTime nowUtc)
        {
            if (HasSubtasks)
            {
                foreach (var s in Subtasks) s.CompleteAll(nowUtc);
                if (!HasRequiredSubtasks && CurrentCount < TargetCount)
                {
                    CurrentCount = TargetCount;
                    LastActivityUtc = nowUtc;
                    LastCompletedUtc = nowUtc;
                }
                return;
            }
            if (CurrentCount >= TargetCount) return;
            CurrentCount = TargetCount;
            LastActivityUtc = nowUtc;
            LastCompletedUtc = nowUtc;
        }

        public void UncheckAll()
        {
            if (HasSubtasks)
            {
                foreach (var s in Subtasks) s.UncheckAll();
            }
            CurrentCount = 0;
            LastCompletedUtc = null;
        }

        /// <summary>
        /// Required-subtask groups derive completion from their children but use the
        /// parent's timestamp as the shared reset anchor. Call this after required-child
        /// mutations so that anchor follows the group's completion state. All-optional
        /// groups keep independent parent progress and stamp themselves directly.
        /// </summary>
        public void SyncGroupAnchor(DateTime nowUtc)
        {
            if (!HasRequiredSubtasks) return;
            LastActivityUtc = nowUtc;
            if (IsDone)
            {
                if (!LastCompletedUtc.HasValue) LastCompletedUtc = nowUtc;
            }
            else
            {
                LastCompletedUtc = null;
            }
        }

        public void ReconcileSubtaskStructure(
            bool wasDone,
            bool hadSubtasks,
            bool hadRequiredSubtasks,
            DateTime nowUtc)
        {
            if (HasSubtasks) TargetCount = 1;

            if (HasRequiredSubtasks)
            {
                CurrentCount = 0;
                SyncGroupAnchor(nowUtc);
                return;
            }

            if (hadRequiredSubtasks || !hadSubtasks)
            {
                TargetCount = 1;
                CurrentCount = wasDone ? 1 : 0;
                if (wasDone)
                {
                    if (!LastCompletedUtc.HasValue) LastCompletedUtc = nowUtc;
                }
                else
                {
                    LastCompletedUtc = null;
                }
            }

            if (!HasSubtasks) EnsureDurationAnchor(nowUtc);
        }

        /// <summary>
        /// Duration's countdown reads LastCompletedUtc/LastActivityUtc as its anchor;
        /// a task that's never been touched has neither, so the countdown stays blank
        /// until it's separately checked once. Call this whenever a Duration-scheduled
        /// task is (re)materialized with no progress yet - fresh creation, an editor
        /// save, a duplicate, or a tab-share import - so the countdown is visible
        /// immediately instead of silently waiting for first progress.
        /// </summary>
        public void EnsureDurationAnchor(DateTime nowUtc)
        {
            if (Schedule == ResetScheduleType.Duration &&
                !LastCompletedUtc.HasValue && !LastActivityUtc.HasValue)
                LastActivityUtc = nowUtc;
        }
    }
}
