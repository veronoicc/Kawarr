using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.Franchises.Events;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Core.Tv.Events;

namespace NzbDrone.Core.Test.ParserTests
{
    [TestFixture]
    public class AnimeTitleIndexFixture : CoreTest<AnimeTitleIndex>
    {
        private List<Series> _library;
        private List<Franchise> _franchises;

        [SetUp]
        public void Setup()
        {
            _library = new List<Series>
            {
                new()
                {
                    Id = 1,
                    AniDbId = 7525,
                    Title = "Ore no Imouto ga Konna ni Kawaii Wake ga Nai",
                    TitleEnglish = "Oreimo",
                    Titles = [new AnimeTitle { Title = "俺の妹がこんなに可愛いわけがない", Language = "ja", Type = AnimeTitleType.Official }]
                },
                new()
                {
                    Id = 2,
                    AniDbId = 9134,
                    Title = "Ore no Imouto ga Konna ni Kawaii Wake ga Nai.",
                    Titles = [new AnimeTitle { Title = "Oreimo", Language = "en", Type = AnimeTitleType.Synonym }]
                }
            };

            _franchises = new List<Franchise> { new() { Id = 1, Title = "Oreimo Franchise", RootAniDbId = 7525 } };

            Mocker.GetMock<ISeriesService>().Setup(s => s.GetAllSeries()).Returns(() => _library);
            Mocker.GetMock<IFranchiseRepository>().Setup(f => f.All()).Returns(() => _franchises);
        }

        [Test]
        public void should_find_every_alias_by_cleaned_title()
        {
            Subject.FindByTitle("俺の妹がこんなに可愛いわけがない".CleanSeriesTitle()).Should().Equal(1);
            Subject.FindByTitle("Oreimo Not A Title".CleanSeriesTitle()).Should().BeEmpty();
        }

        [Test]
        public void should_prefer_own_title_over_synonyms()
        {
            _library[0].Title = "Oreimo";

            Subject.FindByTitle("Oreimo".CleanSeriesTitle()).Should().Equal(1);
        }

        [Test]
        public void should_return_every_entry_when_only_synonyms_match()
        {
            Subject.FindByTitle("Oreimo".CleanSeriesTitle()).Should().BeEquivalentTo(new[] { 1, 2 });
        }

        [Test]
        public void should_find_franchise_root_by_franchise_title()
        {
            Subject.FindByFranchiseTitle("Oreimo Franchise".CleanSeriesTitle()).Should().Equal(1);
            Subject.FindByTitle("Oreimo Franchise".CleanSeriesTitle()).Should().BeEmpty();
        }

        [TestCase("Oreimo - 04 [1080p]", "Oreimo")]
        [TestCase("Oreimo_-_04", "Oreimo")]
        [TestCase("Oreimo Franchise - 04", "Oreimo Franchise")]
        [TestCase("【俺の妹がこんなに可愛いわけがない】 - 04", "【俺の妹がこんなに可愛いわけがない】")]
        public void should_find_longest_alias_at_word_boundary(string text, string alias)
        {
            var match = Subject.FindLongestPrefix(text);

            match.Should().NotBeNull();
            match.Text.Should().Be(alias);
            text.Substring(match.EndIndex).Should().Be(text.Substring(alias.Length));
        }

        [TestCase("Oreimos - 04")]
        [TestCase("Something Oreimo - 04")]
        [TestCase("")]
        public void should_not_match_inside_a_word_or_later_in_the_text(string text)
        {
            Subject.FindLongestPrefix(text).Should().BeNull();
        }

        [Test]
        public void should_not_keep_a_snapshot_that_was_invalidated_while_it_was_built()
        {
            var calls = 0;

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.GetAllSeries())
                  .Returns(() =>
                  {
                      if (calls++ == 0)
                      {
                          Subject.Invalidate();
                      }

                      return _library;
                  });

            Subject.FindByTitle("oreimo");
            Subject.FindByTitle("oreimo");

            calls.Should().Be(2);
        }

        [Test]
        public void should_build_the_snapshot_once_for_concurrent_cold_callers()
        {
            var calls = 0;

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.GetAllSeries())
                  .Returns(() =>
                  {
                      System.Threading.Interlocked.Increment(ref calls);
                      System.Threading.Thread.Sleep(200);

                      return _library;
                  });

            // Resolve the subject once: every access on a cold fixture would otherwise build its own index
            var subject = Subject;

            System.Threading.Tasks.Parallel.For(0, 8, _ => subject.FindByTitle("oreimo"));

            calls.Should().Be(1);
        }

        [Test]
        public void should_invalidate_on_edit_bulk_edit_and_franchise_events()
        {
            Subject.FindByTitle("oreimo");
            Subject.Handle(new SeriesEditedEvent(_library[0], _library[0]));
            Subject.FindByTitle("oreimo");
            Subject.Handle(new SeriesBulkEditedEvent(_library));
            Subject.FindByTitle("oreimo");
            Subject.Handle(new FranchiseUpdatedEvent());
            Subject.FindByTitle("oreimo");

            Mocker.GetMock<ISeriesService>().Verify(s => s.GetAllSeries(), Times.Exactly(4));
        }

        [Test]
        public void should_cache_the_main_story_chain_until_invalidated()
        {
            Mocker.GetMock<IFranchiseService>()
                  .Setup(f => f.GetCachedMainStoryChain(7))
                  .Returns(new List<MainStoryEntry> { new(7525, 1, 12, 0) });

            Subject.GetMainStoryChain(7).Should().ContainSingle();
            Subject.GetMainStoryChain(7).Should().ContainSingle();

            Mocker.GetMock<IFranchiseService>().Verify(f => f.GetCachedMainStoryChain(7), Times.Once());

            Subject.Handle(new FranchiseUpdatedEvent());
            Subject.GetMainStoryChain(7);

            Mocker.GetMock<IFranchiseService>().Verify(f => f.GetCachedMainStoryChain(7), Times.Exactly(2));
        }

        [Test]
        public void should_cache_until_invalidated_by_series_events()
        {
            Subject.FindByTitle("oreimo");

            _library.Add(new Series { Id = 3, AniDbId = 3, Title = "Brand New", Titles = new List<AnimeTitle>() });

            Subject.FindByTitle("brandnew").Should().BeEmpty();

            Subject.Handle(new SeriesAddedEvent(_library.Last()));

            Subject.FindByTitle("brandnew").Should().Equal(3);

            _library.RemoveAt(2);
            Subject.Handle(new SeriesDeletedEvent(new List<Series>(), false, false));

            Subject.FindByTitle("brandnew").Should().BeEmpty();
            Mocker.GetMock<ISeriesService>().Verify(s => s.GetAllSeries(), Times.Exactly(3));
        }
    }
}
