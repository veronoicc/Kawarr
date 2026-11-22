using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using FluentValidation;
using NzbDrone.Core.Annotations;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Validation;

namespace NzbDrone.Core.CustomFormats
{
    public class ReleaseAttributeFieldConverter : ISelectOptionsConverter
    {
        private static readonly Regex WordBoundary = new(@"(?<=[a-z0-9])(?=[A-Z])", RegexOptions.Compiled);

        public List<SelectOption> GetSelectOptions()
        {
            return Enum.GetValues<ReleaseAttribute>()
                .Where(a => a != ReleaseAttribute.None)
                .Select(a => new SelectOption { Value = (int)a, Name = Label(a), Order = (int)a })
                .OrderBy(o => o.Name)
                .ToList();
        }

        private static string Label(ReleaseAttribute attribute)
        {
            return attribute switch
            {
                ReleaseAttribute.AssSubs => "ASS Subs",
                ReleaseAttribute.SrtSubs => "SRT Subs",
                ReleaseAttribute.TenBit => "10-bit",
                ReleaseAttribute.Hevc => "HEVC",
                ReleaseAttribute.Av1 => "AV1",
                _ => WordBoundary.Replace(attribute.ToString(), " ")
            };
        }
    }

    public class ReleaseAttributeSpecificationValidator : AbstractValidator<ReleaseAttributeSpecification>
    {
        public ReleaseAttributeSpecificationValidator()
        {
            RuleFor(c => c.Value).Custom((value, context) =>
            {
                // Exactly one defined flag: zero would match everything, combinations are expressed with several specifications
                if (value <= 0 || (value & (value - 1)) != 0 || !Enum.IsDefined(typeof(ReleaseAttribute), (long)value))
                {
                    context.AddFailure($"Invalid release attribute condition value: {value}");
                }
            });
        }
    }

    public class ReleaseAttributeSpecification : CustomFormatSpecificationBase
    {
        private static readonly ReleaseAttributeSpecificationValidator Validator = new();

        public override int Order => 10;
        public override string ImplementationName => "Release Attribute";

        [FieldDefinition(1, Label = "CustomFormatsSpecificationReleaseAttribute", Type = FieldType.Select, SelectOptions = typeof(ReleaseAttributeFieldConverter))]
        public int Value { get; set; }

        protected override bool IsSatisfiedByWithoutNegate(CustomFormatInput input)
        {
            return input.Attributes.HasFlag((ReleaseAttribute)Value);
        }

        public override NzbDroneValidationResult Validate()
        {
            return new NzbDroneValidationResult(Validator.Validate(this));
        }
    }
}
