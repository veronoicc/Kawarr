using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.Kawarr.Defaults;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Kawarr.Defaults
{
    [TestFixture]
    public class TrashDefaultsSeederFixture : CoreTest<TrashDefaultsSeeder>
    {
        private List<CustomFormat> _formats;

        [SetUp]
        public void Setup()
        {
            _formats = new List<CustomFormat>();

            Mocker.GetMock<ICustomFormatService>()
                  .Setup(s => s.All())
                  .Returns(() => _formats.ToList());

            Mocker.GetMock<ICustomFormatService>()
                  .Setup(s => s.Insert(It.IsAny<CustomFormat>()))
                  .Returns<CustomFormat>(f =>
                  {
                      f.Id = _formats.Count + 1;
                      _formats.Add(f);
                      return f;
                  });
        }

        [Test]
        public void should_seed_all_bundled_custom_formats_once()
        {
            Subject.SeedIfEmpty();

            var count = _formats.Count;

            count.Should().BeGreaterThan(40);
            _formats.Select(f => f.Name).Should().Contain("Anime BD Tier 01").And.OnlyHaveUniqueItems();
            _formats.Should().OnlyContain(f => f.Specifications.Count > 0);

            Subject.SeedIfEmpty();

            _formats.Should().HaveCount(count);
        }

        [Test]
        public void should_not_seed_when_custom_formats_exist()
        {
            _formats.Add(new CustomFormat("User format") { Id = 1 });

            Subject.SeedIfEmpty();

            _formats.Should().ContainSingle();
        }

        [Test]
        public void should_create_anime_profiles_with_trash_scores()
        {
            Subject.SeedIfEmpty();

            var profiles = Subject.CreateProfiles();

            profiles.Select(p => p.Name).Should().Equal("Anime 1080p", "Anime Remux 1080p");

            foreach (var profile in profiles)
            {
                profile.FormatItems.Should().HaveCount(_formats.Count);
                profile.FormatItems.Single(i => i.Format.Name == "Anime BD Tier 01").Score.Should().Be(1400);
                profile.UpgradeAllowed.Should().BeTrue();
                profile.CutoffFormatScore.Should().Be(10000);
            }
        }

        [Test]
        public void should_merge_allowed_qualities_into_one_group_in_the_anime_profile()
        {
            Subject.SeedIfEmpty();

            var profile = Subject.CreateProfiles().First();
            var allowed = profile.Items.Where(i => i.Allowed).ToList();

            allowed.Should().ContainSingle();
            allowed[0].Items.Select(i => i.Quality).Should().BeEquivalentTo(new[]
            {
                Quality.Bluray1080pRemux,
                Quality.Bluray1080p,
                Quality.WEBDL1080p,
                Quality.WEBRip1080p,
                Quality.HDTV1080p,
                Quality.Bluray720p,
                Quality.WEBDL720p,
                Quality.WEBRip720p,
                Quality.HDTV720p
            });
            profile.Cutoff.Should().Be(allowed[0].Id);
            profile.MinFormatScore.Should().Be(0);
        }

        [Test]
        public void should_map_trash_quality_names_to_qualities_in_the_remux_profile()
        {
            Subject.SeedIfEmpty();

            var profile = Subject.CreateProfiles().Last();
            var qualities = profile.Items.SelectMany(i => i.GetQualities()).ToList();

            qualities.Should().NotContainNulls();
            qualities.Select(q => q.Id).Should().OnlyHaveUniqueItems();
            qualities.Should().Contain(new[] { Quality.HDTV1080p, Quality.HDTV720p, Quality.RAWHD, Quality.SDTV, Quality.Bluray1080pRemux });
            profile.MinFormatScore.Should().Be(100);

            var cutoff = profile.Items.Single(i => i.Id == profile.Cutoff);
            cutoff.Name.Should().Be("Bluray 1080p");
            profile.Items.Last().Should().BeSameAs(cutoff);
        }
    }
}
