using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Configuration.Events;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Core.Tv.Events;

namespace NzbDrone.Core.Test.TvTests
{
    [TestFixture]
    public class SeriesTitleLanguageHandlerFixture : CoreTest<SeriesTitleLanguageHandler>
    {
        private Series _series;

        [SetUp]
        public void Setup()
        {
            _series = new Series
            {
                Id = 1,
                AniDbId = 7525,
                Title = "Ore no Imouto ga Konna ni Kawaii Wake ga Nai",
                TitleRomaji = "Ore no Imouto ga Konna ni Kawaii Wake ga Nai",
                TitleEnglish = "Oreimo",
                TitleNative = "俺の妹がこんなに可愛いわけがない",
                Titles = new List<AnimeTitle>()
            };

            Mocker.GetMock<ISeriesRepository>().Setup(r => r.All()).Returns(new List<Series> { _series });
        }

        [Test]
        public void should_retitle_all_entries_when_title_language_changes()
        {
            Mocker.GetMock<IConfigService>().SetupGet(c => c.TitleLanguage).Returns(TitleLanguage.Native);

            Subject.Handle(new ConfigSavedEvent());

            _series.Title.Should().Be("俺の妹がこんなに可愛いわけがない");
            Mocker.GetMock<ISeriesRepository>().Verify(r => r.SetFields(_series, It.IsAny<Expression<Func<Series, object>>[]>()), Times.Once());
        }

        [Test]
        public void should_not_write_when_title_is_unchanged()
        {
            Mocker.GetMock<IConfigService>().SetupGet(c => c.TitleLanguage).Returns(TitleLanguage.Romaji);

            Subject.Handle(new ConfigSavedEvent());

            Mocker.GetMock<ISeriesRepository>().Verify(r => r.SetFields(It.IsAny<Series>(), It.IsAny<Expression<Func<Series, object>>[]>()), Times.Never());
        }

        [Test]
        public void should_apply_main_title_override_on_edit()
        {
            Mocker.GetMock<IConfigService>().SetupGet(c => c.TitleLanguage).Returns(TitleLanguage.Romaji);

            var edited = new Series
            {
                Id = 1,
                Title = _series.Title,
                TitleRomaji = _series.TitleRomaji,
                MainTitleOverride = "Oreimo",
                Titles = new List<AnimeTitle>()
            };

            Subject.Handle(new SeriesEditedEvent(edited, _series));

            edited.Title.Should().Be("Oreimo");
        }
    }
}
