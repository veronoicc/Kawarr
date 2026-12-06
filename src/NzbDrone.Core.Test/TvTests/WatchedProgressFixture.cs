using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.TvTests
{
    [TestFixture]
    public class WatchedProgressFixture
    {
        private Series _series;

        [SetUp]
        public void Setup()
        {
            _series = new Series { Monitored = true };
        }

        private static List<Episode> Regular(int from, int to, bool monitored = true)
        {
            return Enumerable.Range(from, to - from + 1)
                             .Select(n => new Episode { Id = n, EpisodeNumber = n, SeasonNumber = 1, EpisodeType = AniDbEpisodeType.Regular, Monitored = monitored })
                             .ToList();
        }

        private static int[] Numbers(IEnumerable<Episode> episodes) => episodes.Select(e => e.EpisodeNumber).OrderBy(n => n).ToArray();

        [Test]
        public void should_unmonitor_regular_episodes_up_to_progress()
        {
            var episodes = Regular(1, 24);
            episodes.Add(new Episode { Id = 100, EpisodeNumber = 1, SeasonNumber = 0, EpisodeType = AniDbEpisodeType.Special, Monitored = true });

            var (unmonitor, monitor) = WatchedProgress.Plan(_series, episodes, 21, 0);

            Numbers(unmonitor).Should().Equal(Enumerable.Range(1, 21));
            unmonitor.Should().NotContain(e => e.Id == 100);
            monitor.Should().BeEmpty();
        }

        [Test]
        public void should_keep_only_window_monitored()
        {
            var episodes = Regular(1, 26);
            episodes.Single(e => e.EpisodeNumber == 22).Monitored = false;
            episodes.Single(e => e.EpisodeNumber == 23).Monitored = false;

            var (unmonitor, monitor) = WatchedProgress.Plan(_series, episodes, 21, 2);

            Numbers(unmonitor).Should().Equal(Enumerable.Range(1, 21).Concat(Enumerable.Range(24, 3)));
            Numbers(monitor).Should().Equal(22, 23);
        }

        [Test]
        public void should_not_overflow_when_finished()
        {
            var (unmonitor, monitor) = WatchedProgress.Plan(_series, Regular(1, 12), int.MaxValue, 3);

            Numbers(unmonitor).Should().Equal(Enumerable.Range(1, 12));
            monitor.Should().BeEmpty();
        }

        [Test]
        public void should_not_monitor_skipped_filler_or_unmonitored_series()
        {
            var episodes = Regular(1, 24);
            episodes.ForEach(e => e.Monitored = e.EpisodeNumber <= 21 || e.EpisodeNumber > 23);
            episodes.Single(e => e.EpisodeNumber == 22).IsFiller = true;
            _series.SkipFiller = true;

            var (_, monitor) = WatchedProgress.Plan(_series, episodes, 21, 2);

            Numbers(monitor).Should().Equal(23);

            _series.Monitored = false;

            WatchedProgress.Plan(_series, episodes, 21, 2).ToMonitor.Should().BeEmpty();
        }

        [Test]
        public void should_remonitor_regressed_episode_without_window()
        {
            var episodes = Regular(1, 8, false);
            episodes.Single(e => e.EpisodeNumber == 5).WatchedAt = DateTime.UtcNow;

            var (_, monitor) = WatchedProgress.Plan(_series, episodes, 3, 0);

            Numbers(monitor).Should().Equal(5);
        }
    }
}
