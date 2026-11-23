using FluentAssertions;
using FluentValidation;
using NUnit.Framework;
using NzbDrone.Core.Validation;

namespace NzbDrone.Core.Test.ValidationTests
{
    [TestFixture]
    public class StartsOrEndsWithAppNameFixture
    {
        private NameValidator _validator;

        [SetUp]
        public void Setup()
        {
            _validator = new NameValidator();
        }

        [TestCase("Kawarr")]
        [TestCase("Kawarr Home")]
        [TestCase("Home Kawarr")]
        public void should_be_valid_when_name_starts_or_ends_with_app_name(string name)
        {
            _validator.Validate(new NameSettings { Name = name }).IsValid.Should().BeTrue();
        }

        [TestCase("Foo")]
        [TestCase("Radarr")]
        [TestCase("")]
        public void should_not_be_valid_without_app_name(string name)
        {
            _validator.Validate(new NameSettings { Name = name }).IsValid.Should().BeFalse();
        }

        private class NameSettings
        {
            public string Name { get; set; }
        }

        private class NameValidator : AbstractValidator<NameSettings>
        {
            public NameValidator()
            {
                RuleFor(c => c.Name).StartsOrEndsWithAppName();
            }
        }
    }
}
