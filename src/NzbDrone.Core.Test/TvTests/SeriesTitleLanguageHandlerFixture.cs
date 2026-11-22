using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Configuration.Events;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Core.Tv.Events;

namespace NzbDrone.Core.Test.TvTests
{
    [TestFixture]
    public class SeriesTitleLanguageHandlerFixture : CoreTest<SeriesTitleLanguageHandler>
    {
        private Series _series;
        private Episode _episode;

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

            _episode = new Episode
            {
                Id = 10,
                SeriesId = 1,
                AniDbEpisodeNumber = "3",
                Title = "Romaji episode",
                TitleRomaji = "Romaji episode",
                TitleEnglish = "English episode",
                TitleNative = "ネイティブ"
            };

            Mocker.GetMock<ISeriesRepository>().Setup(r => r.All()).Returns(new List<Series> { _series });
            Mocker.GetMock<IEpisodeRepository>().Setup(r => r.GetEpisodes(1)).Returns(new List<Episode> { _episode });
            Mocker.GetMock<IConfigService>().SetupGet(c => c.TitleLanguage).Returns(TitleLanguage.Romaji);
        }

        private void GivenLanguageChangedTo(TitleLanguage language)
        {
            // The handler remembers the language it was created with; create it before the change.
            Subject.Should().NotBeNull();

            Mocker.GetMock<IConfigService>().SetupGet(c => c.TitleLanguage).Returns(language);
        }

        [Test]
        public void should_retitle_entries_and_episodes_when_title_language_changes()
        {
            GivenLanguageChangedTo(TitleLanguage.Native);

            Subject.Handle(new ConfigSavedEvent());

            _series.Title.Should().Be("俺の妹がこんなに可愛いわけがない");
            _episode.Title.Should().Be("ネイティブ");
            Mocker.GetMock<ISeriesRepository>().Verify(r => r.SetFields(_series, It.IsAny<Expression<Func<Series, object>>[]>()), Times.Once());
            Mocker.GetMock<IEpisodeRepository>().Verify(r => r.SetFields(It.Is<IList<Episode>>(l => l.Count == 1), It.IsAny<Expression<Func<Episode, object>>[]>()), Times.Once());
            Mocker.GetMock<IEventAggregator>().Verify(e => e.PublishEvent(It.IsAny<SeriesUpdatedEvent>()), Times.Once());
        }

        [Test]
        public void should_fall_back_to_romaji_for_episodes_without_an_english_title_when_english_is_preferred()
        {
            _episode.TitleEnglish = null;

            GivenLanguageChangedTo(TitleLanguage.English);

            Subject.Handle(new ConfigSavedEvent());

            _episode.Title.Should().Be("Romaji episode");
        }

        [Test]
        public void should_use_episode_number_when_no_title_is_known()
        {
            _episode.TitleRomaji = null;
            _episode.TitleEnglish = null;
            _episode.TitleNative = null;

            GivenLanguageChangedTo(TitleLanguage.English);

            Subject.Handle(new ConfigSavedEvent());

            _episode.Title.Should().Be("Episode 3");
        }

        [Test]
        public void should_do_nothing_on_a_later_save_when_title_language_did_not_change()
        {
            Subject.Handle(new ConfigSavedEvent());

            Subject.Handle(new ConfigSavedEvent());

            Mocker.GetMock<ISeriesRepository>().Verify(r => r.All(), Times.Once());
            Mocker.GetMock<IEventAggregator>().Verify(e => e.PublishEvent(It.IsAny<SeriesUpdatedEvent>()), Times.Never());
        }

        [Test]
        public void should_apply_main_title_override_on_edit()
        {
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
