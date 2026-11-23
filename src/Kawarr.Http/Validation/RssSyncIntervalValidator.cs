using FluentValidation.Validators;

namespace Kawarr.Http.Validation
{
    public class RssSyncIntervalValidator : PropertyValidator
    {
        protected override string GetDefaultMessageTemplate() => "Must be between 5 and 120 or 0 to disable";

        protected override bool IsValid(PropertyValidatorContext context)
        {
            if (context.PropertyValue == null)
            {
                return true;
            }

            var value = (int)context.PropertyValue;

            if (value == 0)
            {
                return true;
            }

            return value is >= 5 and <= 120;
        }
    }
}
