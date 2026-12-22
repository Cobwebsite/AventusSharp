using AventusSharp.Localization;
using System;
using System.Threading.Tasks;

namespace AventusSharp.Routes.Attributes
{

    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public class Required : ValidationRequest
    {
        private string Msg;

        public Required(string msg = "")
        {
            Msg = msg;
        }


        public override Task<ValidationRequestResult> IsValid(object? value, ValidationRequestContext context)
        {
            if (value == null)
            {
                string msg = Msg == "" ? AventusTranslations.Get(AventusMessageKeys.Validation.Required, context.FieldName) : Msg;
                return Task.FromResult(new ValidationRequestResult(msg, context.FieldName));
            }
            return Task.FromResult(ValidationRequestResult.Success);
        }
    }
}
