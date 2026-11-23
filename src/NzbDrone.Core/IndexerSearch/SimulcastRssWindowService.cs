using System;
using System.Linq;
using NLog;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Jobs;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.IndexerSearch
{
    public class SimulcastRssWindowCommand : Command
    {
        public override bool SendUpdatesToClient => false;
    }

    public class SimulcastRssWindowService : IExecute<SimulcastRssWindowCommand>
    {
        private static readonly int[] WindowMinutes = { 5, 15, 30 };

        private readonly IEpisodeService _episodeService;
        private readonly ITaskManager _taskManager;
        private readonly IManageCommandQueue _commandQueue;
        private readonly Logger _logger;

        public SimulcastRssWindowService(IEpisodeService episodeService,
                                         ITaskManager taskManager,
                                         IManageCommandQueue commandQueue,
                                         Logger logger)
        {
            _episodeService = episodeService;
            _taskManager = taskManager;
            _commandQueue = commandQueue;
            _logger = logger;
        }

        public void Execute(SimulcastRssWindowCommand message)
        {
            var rssTask = _taskManager.GetAll().SingleOrDefault(t => t.TypeName == typeof(RssSyncCommand).FullName);

            // RSS disabled by the user, or a sync just started.
            if (rssTask == null || rssTask.Interval == 0 || rssTask.LastStartTime > DateTime.UtcNow.AddMinutes(-4))
            {
                return;
            }

            var now = DateTime.UtcNow;
            var latest = TimeSpan.FromMinutes(WindowMinutes.Max() + 1);

            // AvailableAtUtc already folds in stream/dub time and the streaming delay, so only the last half hour needs checking.
            var due = _episodeService.EpisodesBetweenDates(now - latest, now, false, true)
                                     .Any(e => IsInWindow(now - e.AvailableAtUtc));

            if (due)
            {
                _logger.Debug("Simulcast release window reached, queueing RSS sync");
                _commandQueue.Push(new RssSyncCommand(), CommandPriority.Normal, CommandTrigger.Scheduled);
            }
        }

        private static bool IsInWindow(TimeSpan? sinceRelease)
        {
            return sinceRelease.HasValue && WindowMinutes.Any(m => Math.Abs((sinceRelease.Value - TimeSpan.FromMinutes(m)).TotalMinutes) <= 1);
        }
    }
}
