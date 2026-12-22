using System;
using System.Collections.Generic;
using System.Linq;
using AventusSharp.Scheduler.Cron;
using AventusSharp.Scheduler.Unit;

namespace AventusSharp.Scheduler
{
    /// <summary>
    /// A job schedule.
    /// </summary>
    public class Schedule
    {
        private readonly object _stateSync = new();
        private DateTime _nextRun;
        private DateTime _nextRunUtc;

        /// <summary>
        /// Date and time of the next run of this job schedule.
        /// </summary>
        public DateTime NextRun
        {
            get { lock (_stateSync) return _nextRun; }
            internal set { lock (_stateSync) _nextRun = value; }
        }

        internal DateTime NextRunUtc
        {
            get { lock (_stateSync) return _nextRunUtc; }
            set { lock (_stateSync) _nextRunUtc = value; }
        }

        internal TimeZoneInfo? ScheduledTimeZone { get; set; }

        /// <summary>
        /// Name of this job schedule.
        /// </summary>
        public string? Name { get; internal set; }

        /// <summary>
        /// Flag indicating if this job schedule is disabled.
        /// </summary>
        public bool Disabled { get; private set; }

        internal List<Action> Jobs { get; private set; }

        internal Func<DateTime, DateTime>? CalculateNextRun { get; set; }

        internal TimeSpan DelayRunFor { get; set; }

        internal ICollection<Schedule> AdditionalSchedules { get; set; }

        internal Schedule? Parent { get; set; }

        internal bool PendingRunOnce { get; set; }

        internal object? Reentrant { get; set; }

        /// <summary>
        /// Schedules a new job in the registry.
        /// </summary>
        /// <param name="action">Job to schedule.</param>
        public Schedule(Action action) : this(new[] { action }) { }

        /// <summary>
        /// Schedules a new job in the registry.
        /// </summary>
        /// <param name="action">Job to schedule.</param>
        /// <param name="name">Job name.</param>
        public Schedule(Action action, string name) : this(new[] { action })
        {
            Name = name;
        }

        /// <summary>
        /// Schedules a new job in the registry.
        /// </summary>
        /// <param name="actions">Jobs to schedule</param>
        public Schedule(IEnumerable<Action> actions)
        {
            Disabled = false;
            Jobs = actions.ToList();
            AdditionalSchedules = new List<Schedule>();
            PendingRunOnce = false;
            Reentrant = null;
        }

        /// <summary>
        /// Schedules a new job in the registry.
        /// </summary>
        /// <param name="actions">Jobs to schedule</param>
        public Schedule(Action[] actions) : this((IEnumerable<Action>)actions)
        {

        }

        /// <summary>
        /// Executes the job regardless its schedule.
        /// </summary>
        public void Execute()
        {
            JobManager.RunJob(this);
        }

        /// <summary>
        /// Schedules another job to be run with this schedule.
        /// </summary>
        /// <param name="job">Job to run.</param>
        public Schedule AndThen(Action job)
        {
            if (job == null)
            {
                throw new ArgumentNullException("job");
            }

            Jobs.Add(job);
            return this;
        }

        /// <summary>
        /// Schedules another job to be run with this schedule.
        /// </summary>
        /// <param name="job">Job to run.</param>
        public Schedule AndThen(IJob job)
        {
            if (job == null)
            {
                throw new ArgumentNullException("job");
            }

            Jobs.Add(JobManager.GetJobAction(job));
            return this;
        }

        /// <summary>
        /// Schedules another job to be run with this schedule.
        /// </summary>
        /// <param name="job">Job to run.</param>
        public Schedule AndThen(Func<IJob> job)
        {
            if (job == null)
            {
                throw new ArgumentNullException("job");
            }

            Jobs.Add(JobManager.GetJobAction(job));
            return this;
        }


        /// <summary>
        /// Schedules another job to be run with this schedule.
        /// </summary>
        /// <typeparam name="T">Job to run.</typeparam>
        public Schedule AndThen<T>() where T : IJob
        {
            Jobs.Add(JobManager.GetJobAction<T>());
            return this;
        }

        /// <summary>
        /// Runs the job now.
        /// </summary>
        public SpecificTimeUnit ToRunNow()
        {
            return new SpecificTimeUnit(this);
        }

        /// <summary>
        /// Runs the job according to the given interval.
        /// </summary>
        /// <param name="interval">Interval to wait.</param>
        public TimeUnit ToRunEvery(int interval)
        {
            if (interval <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(interval),
                    "A recurring interval must be greater than zero.");
            }
            return new TimeUnit(this, interval);
        }

        /// <summary>
        /// Runs the job once after the given interval.
        /// </summary>
        /// <param name="interval">Interval to wait.</param>
        public TimeUnit ToRunOnceIn(int interval)
        {
            if (interval <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(interval),
                    "A delayed execution interval must be greater than zero.");
            }
            PendingRunOnce = true;
            return new TimeUnit(this, interval);
        }

        /// <summary>
        /// Runs the job once at the given time.
        /// </summary>
        /// <param name="hours">The hours (0 through 23).</param>
        /// <param name="minutes">The minutes (0 through 59).</param>
        public SpecificTimeUnit ToRunOnceAt(int hours, int minutes)
        {
            DateTime today = JobManager.GetNow(this).Date;
            DateTime dateTime =
                new DateTime(today.Year, today.Month, today.Day, hours, minutes, 0);

            return ToRunOnceAt(dateTime < JobManager.GetNow(this) ? dateTime.AddDays(1) : dateTime);
        }

        /// <summary>
        /// Runs the job once at the given time.
        /// </summary>
        /// <param name="time">The time to run.</param>
        public SpecificTimeUnit ToRunOnceAt(DateTime time)
        {
            CalculateNextRun = x => DelayRunFor > TimeSpan.Zero ? time.Add(DelayRunFor) : time;
            PendingRunOnce = true;

            return new SpecificTimeUnit(this);
        }

        public void Cron(Action<CronBuilder> build)
        {
            var builder = new CronBuilder();
            build(builder);
            var cron = new CronTimeCalculator(builder.ToString());
            CalculateNextRun = (x) => cron.Calculate(x);
        }
        public void Cron(string cronExpression)
        {
            var cron = new CronTimeCalculator(cronExpression);
            CalculateNextRun = (x) => cron.Calculate(x);
        }

        /// <summary>
        /// Uses the specified time zone for this schedule instead of the
        /// scheduler's default time zone.
        /// </summary>
        public Schedule TimeZone(TimeZoneInfo timeZone)
        {
            ArgumentNullException.ThrowIfNull(timeZone);
            ScheduledTimeZone = timeZone;
            return this;
        }

        /// <summary>
        /// Assigns a name to this job schedule.
        /// </summary>
        /// <param name="name">Name to assign</param>
        public Schedule WithName(string name)
        {
            Name = name;
            return this;
        }

        /// <summary>
        /// Sets this job schedule as non reentrant.
        /// </summary>
        public Schedule NonReentrant()
        {
            Reentrant = Reentrant ?? new object();
            return this;
        }

        /// <summary>
        /// Disables this job schedule.
        /// </summary>
        public void Disable()
        {
            Disabled = true;
        }

        /// <summary>
        /// Enables this job schedule.
        /// </summary>
        public void Enable()
        {
            Disabled = false;
        }
    }
}
