using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Kawarr.Api.V3.Episodes;
using NUnit.Framework;
using NzbDrone.Integration.Test.Client;

namespace NzbDrone.Integration.Test.ApiTests
{
    [TestFixture]
    public class CalendarFixture : IntegrationTest
    {
        public ClientBase<EpisodeResource> Calendar;

        protected override void InitRestClients()
        {
            base.InitRestClients();

            Calendar = new ClientBase<EpisodeResource>(RestClient, ApiKey, "calendar");
        }

        [Test]
        public void should_be_able_to_get_episodes()
        {
            var series = EnsureSeries(ShingekiAniDbId, ShingekiTitle, true);

            var request = Calendar.BuildRequest();
            request.AddParameter("start", new DateTime(2013, 4, 20).ToString("s") + "Z");
            request.AddParameter("end", new DateTime(2013, 4, 22).ToString("s") + "Z");
            var items = Calendar.Get<List<EpisodeResource>>(request);

            items = items.Where(v => v.SeriesId == series.Id && v.SeasonNumber == 1).ToList();

            items.Should().HaveCount(1);
            items.First().Title.Should().Be("Zetsubou no Naka de Nibuku Hikaru: Jinrui no Saiki (1)");
        }

        [Test]
        public void should_not_be_able_to_get_unmonitored_episodes()
        {
            var series = EnsureSeries(ShingekiAniDbId, ShingekiTitle, false);

            var request = Calendar.BuildRequest();
            request.AddParameter("start", new DateTime(2013, 4, 20).ToString("s") + "Z");
            request.AddParameter("end", new DateTime(2013, 4, 22).ToString("s") + "Z");
            request.AddParameter("unmonitored", "false");
            var items = Calendar.Get<List<EpisodeResource>>(request);

            items = items.Where(v => v.SeriesId == series.Id).ToList();

            items.Should().BeEmpty();
        }

        [Test]
        public void should_be_able_to_get_unmonitored_episodes()
        {
            var series = EnsureSeries(ShingekiAniDbId, ShingekiTitle, false);

            var request = Calendar.BuildRequest();
            request.AddParameter("start", new DateTime(2013, 4, 20).ToString("s") + "Z");
            request.AddParameter("end", new DateTime(2013, 4, 22).ToString("s") + "Z");
            request.AddParameter("unmonitored", "true");
            var items = Calendar.Get<List<EpisodeResource>>(request);

            items = items.Where(v => v.SeriesId == series.Id && v.SeasonNumber == 1).ToList();

            items.Should().HaveCount(1);
            items.First().Title.Should().Be("Zetsubou no Naka de Nibuku Hikaru: Jinrui no Saiki (1)");
        }
    }
}
