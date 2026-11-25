using System.Collections.Generic;
using FluentAssertions;
using FluentValidation;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Core.Validation.Paths;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.ValidationTests
{
    [TestFixture]
    public class SeriesPathValidatorFixture : CoreTest<SeriesPathValidator>
    {
        private string _shared;

        public class SeriesLike
        {
            public int Id { get; set; }
            public int FranchiseId { get; set; }
            public string Path { get; set; }
        }

        public class ConfigLike
        {
            public int Id { get; set; }
            public string RecycleBin { get; set; }
        }

        [SetUp]
        public void Setup()
        {
            _shared = @"C:\Test\TV\Attack on Titan".AsOsAgnostic();

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.GetAllSeriesPaths())
                  .Returns(new Dictionary<int, string> { { 1, _shared } });

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.GetSeries(It.IsAny<IEnumerable<int>>()))
                  .Returns(new List<Series> { new Series { Id = 1, FranchiseId = 5, Path = _shared } });

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.GetSeries(2))
                  .Returns(new Series { Id = 2, FranchiseId = 5, Path = @"C:\Test\TV\Other".AsOsAgnostic() });
        }

        private bool Valid<T>(T instance, System.Linq.Expressions.Expression<System.Func<T, string>> path)
        {
            var validator = new InlineValidator<T>();
            validator.RuleFor(path).SetValidator(Subject);

            return validator.Validate(instance).IsValid;
        }

        [Test]
        public void should_reject_a_non_series_resource_using_an_entry_folder()
        {
            Valid(new ConfigLike { RecycleBin = _shared }, c => c.RecycleBin).Should().BeFalse();
        }

        [Test]
        public void should_reject_edit_with_franchise_zero_on_an_unrelated_entry_folder()
        {
            // The stored entry 3 belongs to no franchise
            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.GetSeries(3))
                  .Returns(new Series { Id = 3, FranchiseId = 0 });

            Valid(new SeriesLike { Id = 3, FranchiseId = 0, Path = _shared }, c => c.Path).Should().BeFalse();
        }

        [Test]
        public void should_ignore_the_franchise_id_a_client_sends_on_edit()
        {
            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.GetSeries(3))
                  .Returns(new Series { Id = 3, FranchiseId = 9 });

            Valid(new SeriesLike { Id = 3, FranchiseId = 5, Path = _shared }, c => c.Path).Should().BeFalse();
        }

        [Test]
        public void should_allow_a_sibling_of_the_same_franchise_on_edit()
        {
            Valid(new SeriesLike { Id = 2, FranchiseId = 0, Path = _shared }, c => c.Path).Should().BeTrue();
        }

        [Test]
        public void should_allow_a_new_series_without_franchise_yet_and_reject_a_foreign_franchise()
        {
            Valid(new SeriesLike { Id = 0, FranchiseId = 0, Path = _shared }, c => c.Path).Should().BeTrue();
            Valid(new SeriesLike { Id = 0, FranchiseId = 5, Path = _shared }, c => c.Path).Should().BeTrue();
            Valid(new SeriesLike { Id = 0, FranchiseId = 6, Path = _shared }, c => c.Path).Should().BeFalse();
        }
    }
}
