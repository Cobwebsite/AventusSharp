using AventusSharp.Localization;
using System;
using System.Threading.Tasks;

namespace AventusSharp.Routes.Attributes
{
    public enum SizeEnum
    {
        MaxVarChar,
        Text,
        MediumText,
        LongText
    }
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public class Size : ValidationRequest
    {
        public int Max { get; private set; } = 255;
        public int Min { get; private set; }

        public SizeEnum? SizeType { get; private set; } = null;
        private string Msg;

        public Size(int min, int max, string msg = "")
        {
            Min = min;
            Max = max;
            Msg = msg;
        }

        public Size(int max, string msg = "") : this(0, max, msg) { }

        public Size(int min, SizeEnum max, string msg = "")
        {
            Min = min;
            SizeType = max;
            Msg = msg;
        }
        public Size(SizeEnum max, string msg = "") : this(0, max, msg) { }


        public override Task<ValidationRequestResult> IsValid(object? value, ValidationRequestContext context)
        {
            if (value is string casted)
            {
                if (SizeType == null)
                {
                    if (casted.Length > Max || casted.Length < Min)
                    {
                        string msg = Msg == "" ? AventusTranslations.Get(AventusMessageKeys.Validation.SizeRange, context.FieldName, Min, Max) : Msg;
                        return Task.FromResult(new ValidationRequestResult(msg, context.FieldName));
                    }
                }
                else
                {
                    if (casted.Length < Min)
                    {
                        string msg = Msg == "" ? AventusTranslations.Get(AventusMessageKeys.Validation.SizeMinimum, context.FieldName, Min) : Msg;
                        return Task.FromResult(new ValidationRequestResult(msg, context.FieldName));
                    }
                }
            }
            return Task.FromResult(ValidationRequestResult.Success);
        }
    }
}
