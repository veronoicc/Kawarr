using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MetadataSource.AniDb
{
    [TestFixture]
    public class AniDbTitlesRepositoryFixture : DbTest<AniDbTitlesRepository, AniDbTitle>
    {
        private static AniDbTitle Title(int aid, string title, string type = "main", string lang = "x-jat")
        {
            return new AniDbTitle { AniDbId = aid, Title = title, Type = type, Language = lang, CleanTitle = Parser.Parser.CleanSeriesTitle(title) };
        }

        [Test]
        public void should_replace_all_and_search_by_clean_title()
        {
            Subject.ReplaceAll(new List<AniDbTitle> { Title(1, "Naruto"), Title(1, "Naruto Old"), Title(2, "Boruto: Naruto Next Generations") });
            Subject.ReplaceAll(new List<AniDbTitle> { Title(1, "Naruto"), Title(2, "Boruto: Naruto Next Generations"), Title(3, "Bleach") });

            Subject.FindByCleanTitleContaining("naruto", 100).Select(t => t.AniDbId).Should().BeEquivalentTo(new[] { 1, 2 });
            Subject.FindByAniDbId(3).Should().ContainSingle();
            Subject.Count().Should().Be(3);
        }

        [Test]
        public void should_order_exact_then_prefix_then_contains_before_limiting()
        {
            Subject.ReplaceAll(new List<AniDbTitle>
            {
                Title(1, "Boruto Naruto Next"),
                Title(2, "Naruto Shippuuden"),
                Title(3, "Naruto"),
                Title(4, "Another Naruto")
            });

            Subject.FindByCleanTitleContaining("naruto", 2).Select(t => t.AniDbId).Should().Equal(3, 2);
        }

        [Test]
        public void should_treat_like_wildcards_literally()
        {
            Subject.ReplaceAll(new List<AniDbTitle> { Title(1, "Abc"), Title(2, "100%") });

            Subject.FindByCleanTitleContaining("%", 10).Should().BeEmpty();
            Subject.FindByCleanTitleContaining("_", 10).Should().BeEmpty();
        }

        [Test]
        public void should_roll_back_replace_when_insert_fails()
        {
            Subject.ReplaceAll(new List<AniDbTitle> { Title(1, "Naruto") });

            // null Title violates the NOT NULL constraint halfway through the batch
            Action act = () => Subject.ReplaceAll(new List<AniDbTitle> { Title(2, "Bleach"), new AniDbTitle { AniDbId = 3, Title = null, CleanTitle = "x", Type = "main", Language = "en" } });

            act.Should().Throw<Exception>();
            AllStoredModels.Select(t => t.AniDbId).Should().Equal(1);
        }
    }
}
