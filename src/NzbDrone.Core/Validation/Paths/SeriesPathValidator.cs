using System.Linq;
using FluentValidation.Validators;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Validation.Paths
{
    public class SeriesPathValidator : PropertyValidator
    {
        private readonly ISeriesService _seriesService;

        public SeriesPathValidator(ISeriesService seriesService)
        {
            _seriesService = seriesService;
        }

        protected override string GetDefaultMessageTemplate() => "Path '{path}' is already configured for another series";

        protected override bool IsValid(PropertyValidatorContext context)
        {
            if (context.PropertyValue == null)
            {
                return true;
            }

            var path = context.PropertyValue.ToString();

            context.MessageFormatter.AppendArgument("path", path);

            var instance = context.ParentContext.InstanceToValidate;
            var instanceId = (int)instance.GetType().GetProperty("Id").GetValue(instance);

            // Skip the path for this series and any invalid paths
            var sharing = _seriesService.GetAllSeriesPaths()
                                        .Where(s => s.Key != instanceId &&
                                                    s.Value.IsPathValid(PathValidationType.CurrentOs) &&
                                                    s.Value.PathEquals(path))
                                        .Select(s => s.Key)
                                        .ToList();

            if (sharing.Empty())
            {
                return true;
            }

            // The entries of one franchise share the franchise folder. Without a franchise id yet (API add) the
            // check is repeated by the add validator once the franchise is resolved.
            var franchiseId = instance.GetType().GetProperty("FranchiseId")?.GetValue(instance) as int? ?? 0;

            return franchiseId == 0 || _seriesService.GetSeries(sharing).All(s => s.FranchiseId == franchiseId);
        }
    }
}
