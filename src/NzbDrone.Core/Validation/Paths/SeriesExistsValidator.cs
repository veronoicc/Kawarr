using System;
using FluentValidation.Validators;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Validation.Paths
{
    // Validates an AniDB id: each AniDB entry can be in the library once.
    public class SeriesExistsValidator : PropertyValidator
    {
        private readonly ISeriesService _seriesService;

        public SeriesExistsValidator(ISeriesService seriesService)
        {
            _seriesService = seriesService;
        }

        protected override string GetDefaultMessageTemplate() => "This anime has already been added";

        protected override bool IsValid(PropertyValidatorContext context)
        {
            if (context.PropertyValue == null)
            {
                return true;
            }

            var aniDbId = Convert.ToInt32(context.PropertyValue.ToString());

            return !_seriesService.AllSeriesAniDbIds().ContainsValue(aniDbId);
        }
    }
}
