using System;
using System.Collections.Generic;
using System.Linq;
using FluentValidation;
using NzbDrone.Core.Annotations;
using NzbDrone.Core.Tv;
using NzbDrone.Core.Validation;

namespace NzbDrone.Core.AutoTagging.Specifications
{
    // Unknown only exists on lookup results, never on library series, so it is not offered as a condition
    public class StatusSpecificationFieldConverter : ISelectOptionsConverter
    {
        public List<SelectOption> GetSelectOptions()
        {
            return Enum.GetValues<SeriesStatusType>()
                .Where(s => s != SeriesStatusType.Unknown)
                .Select(s => new SelectOption { Value = (int)s, Name = s.ToString(), Order = (int)s })
                .OrderBy(o => o.Order)
                .ToList();
        }
    }

    public class StatusSpecificationValidator : AbstractValidator<StatusSpecification>
    {
    }

    public class StatusSpecification : AutoTaggingSpecificationBase
    {
        private static readonly StatusSpecificationValidator Validator = new();

        public override int Order => 1;
        public override string ImplementationName => "Status";

        [FieldDefinition(1, Label = "AutoTaggingSpecificationStatus", Type = FieldType.Select, SelectOptions = typeof(StatusSpecificationFieldConverter))]
        public int Status { get; set; }

        protected override bool IsSatisfiedByWithoutNegate(Series series)
        {
            return series.Status == (SeriesStatusType)Status;
        }

        public override NzbDroneValidationResult Validate()
        {
            return new NzbDroneValidationResult(Validator.Validate(this));
        }
    }
}
