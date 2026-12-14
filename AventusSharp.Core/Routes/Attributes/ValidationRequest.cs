
using AventusSharp.Data;
using AventusSharp.Tools;

namespace AventusSharp.Routes.Attributes;


[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
public abstract class ValidationRequest : System.Attribute
{
    public abstract Task<ValidationRequestResult> IsValid(object? value, ValidationRequestContext context);
}

public class ValidationRequestContext
{
    public string FieldName { get; set; }
    public Type FieldType { get; set; }
    public Type? ReflectedType { get; set; }
    public object? Item { get; set; }

    public ValidationRequestContext(string fieldName, Type fieldType, Type? reflectedType, object? item)
    {
        FieldName = fieldName;
        FieldType = fieldType;
        ReflectedType = reflectedType;
        Item = item;
    }
}

public class ValidationRequestResult
{
    private static ValidationRequestResult success = new();
    public static ValidationRequestResult Success { get => success; set => success = value; }

    public List<GenericError> Errors { get; set; } = new List<GenericError>();

    public ValidationRequestResult()
    {
    }
    public ValidationRequestResult(string msg, string? fieldName = null)
    {
        RouteError error = new RouteError(RouteErrorCode.ValidationError, msg);
        if (fieldName != null)
            error.Details.Add(new FieldErrorInfo(fieldName));
        Errors.Add(error);
    }
}
