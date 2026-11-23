using System;
using System.Linq;
using NLog;
using NzbDrone.Core.Configuration;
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
        private readonly IConfigService _configService;
        private readonly Logger _logger;

        public SimulcastRssWindowService(IEpisodeService episodeService,
                                         ITaskManager taskManager,
                                         IManageCommandQueue commandQueue,
                                         IConfigService configService,
                                         Logger logger)
        {
            _episodeService = episodeService;
            _taskManager = taskManager;
            _commandQueue = commandQueue;
            _configService = configService;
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
            var delay = TimeSpan.FromMinutes(_configService.StreamingDelayMinutes);

            // ponytail: candidates are episodes with a JST air date within ±1 day; stream times further away are ignored.
            var due = _episodeService.EpisodesBetweenDates(now.AddDays(-1), now.AddDays(1), false, true)
                                     .Any(e => IsInWindow(now - (e.StreamAirDateUtc ?? e.AirDateUtc + delay)));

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
