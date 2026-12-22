using AventusSharp.Localization;
using AventusSharp.Data.Manager;
using AventusSharp.Tools;
using System;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading.Tasks;

namespace AventusSharp.Data.Attributes
{
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public class Unique : ValidationAttribute
    {
        private static readonly MethodInfo ValidateMethod = typeof(Unique).GetMethod(
            nameof(Validate), BindingFlags.NonPublic | BindingFlags.Instance)!;

        protected string? message;

        public Unique() { }

        public Unique(string message)
        {
            this.message = message;
        }

        public override Task<ValidationResult> IsValid(object? value, ValidationContext context)
        {
            if (value == null || context.Entity == null || context.TableInfo.DM == null)
            {
                return Task.FromResult(ValidationResult.Success);
            }

            if (context.FieldType.IsEnum && value is string enumValue)
            {
                value = Enum.Parse(context.FieldType, enumValue);
            }

            return (Task<ValidationResult>)ValidateMethod.MakeGenericMethod(context.TableInfo.Type)
                .Invoke(this, [value, context])!;
        }

        private async Task<ValidationResult> Validate<T>(object value, ValidationContext context)
            where T : IStorableEntity
        {
            var parameter = Expression.Parameter(typeof(T), "item");
            var field = Expression.PropertyOrField(parameter, context.FieldName);
            var comparison = Expression.Equal(field, Expression.Convert(Expression.Constant(value), field.Type));
            var query = context.TableInfo.DM!.CreateQuery<T>()
                .Where(Expression.Lambda<Func<T, bool>>(comparison, parameter));

            if (context.Action == StorableAction.Update)
            {
                var key = context.TableInfo.CreateKeyPredicate<T>(context.Entity!.UntypedKey);
                if (!key.Success || key.Result == null)
                {
                    return new ValidationResult { Errors = key.Errors };
                }
                query.Where(Expression.Lambda<Func<T, bool>>(Expression.Not(key.Result.Body), key.Result.Parameters));
            }

            var result = await query.Take(1).RunWithError();
            if (!result.Success)
            {
                return new ValidationResult { Errors = result.Errors };
            }
            return result.Result?.Count > 0
                ? new ValidationResult(message ?? AventusTranslations.Get(AventusMessageKeys.Validation.Unique), context.FieldName)
                : ValidationResult.Success;
        }
    }
}
