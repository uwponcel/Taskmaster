using Taskmaster.Models;
using Taskmaster.UI;
using Xunit;

namespace Taskmaster.Tests.UI
{
    public class TaskEditValidationTests
    {
        [Fact]
        public void Validate_RequiresTaskName()
        {
            var result = Validate(name: " ");

            Assert.Equal("Enter a task name.", result);
        }

        [Fact]
        public void Validate_RejectsInvalidLocalTime()
        {
            var result = Validate(
                schedule: ResetScheduleType.LocalTime,
                localTime: "25:00");

            Assert.Equal(
                "Local time needs to use HH:mm, for example 19:30.",
                result);
        }

        [Fact]
        public void Validate_RejectsNonPositiveCooldown()
        {
            var result = Validate(
                schedule: ResetScheduleType.Duration,
                duration: "0:00:00");

            Assert.Equal(
                "Cooldown needs to be greater than zero, for example 1:00:00.",
                result);
        }

        [Fact]
        public void Validate_RequiresLeafCountWithinRange()
        {
            var result = Validate(count: "1000");

            Assert.Equal(
                "Count needs to be a whole number from 1 to 999.",
                result);
        }

        [Fact]
        public void Validate_IgnoresCountForTaskWithSubtasks()
        {
            var result = Validate(count: "not used", hasSubtasks: true);

            Assert.Null(result);
        }

        [Fact]
        public void Validate_RejectsUnnamedSubtask()
        {
            var result = TaskEditValidation.Validate(
                "Task",
                ResetScheduleType.Never,
                "12:00",
                "1:00:00",
                "1",
                true,
                new[] { "First", " " });

            Assert.Equal(
                "Each subtask needs a name. Enter a name or delete the empty row.",
                result);
        }

        private static string Validate(
            string name = "Task",
            ResetScheduleType schedule = ResetScheduleType.Never,
            string localTime = "12:00",
            string duration = "1:00:00",
            string count = "1",
            bool hasSubtasks = false)
        {
            return TaskEditValidation.Validate(
                name,
                schedule,
                localTime,
                duration,
                count,
                hasSubtasks,
                new[] { "Subtask" });
        }
    }
}
