using System;

namespace AventusSharp.Routes.Attributes;

/// <summary>Runs the listed validator types first, in the specified order.</summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
public abstract class ValidationOrder : Attribute
{
    internal Type[] ValidatorTypes { get; }

    private protected ValidationOrder(params Type[] validatorTypes)
    {
        ValidatorTypes = validatorTypes;
    }
}

public sealed class ValidationOrder<T1, T2> : ValidationOrder
    where T1 : ValidationRequest
    where T2 : ValidationRequest
{
    public ValidationOrder() : base(typeof(T1), typeof(T2))
    {
    }
}

public sealed class ValidationOrder<T1, T2, T3> : ValidationOrder
    where T1 : ValidationRequest
    where T2 : ValidationRequest
    where T3 : ValidationRequest
{
    public ValidationOrder() : base(typeof(T1), typeof(T2), typeof(T3))
    {
    }
}

public sealed class ValidationOrder<T1, T2, T3, T4> : ValidationOrder
    where T1 : ValidationRequest
    where T2 : ValidationRequest
    where T3 : ValidationRequest
    where T4 : ValidationRequest
{
    public ValidationOrder() : base(typeof(T1), typeof(T2), typeof(T3), typeof(T4))
    {
    }
}

public sealed class ValidationOrder<T1, T2, T3, T4, T5> : ValidationOrder
    where T1 : ValidationRequest
    where T2 : ValidationRequest
    where T3 : ValidationRequest
    where T4 : ValidationRequest
    where T5 : ValidationRequest
{
    public ValidationOrder() : base(typeof(T1), typeof(T2), typeof(T3), typeof(T4), typeof(T5))
    {
    }
}

public sealed class ValidationOrder<T1, T2, T3, T4, T5, T6> : ValidationOrder
    where T1 : ValidationRequest
    where T2 : ValidationRequest
    where T3 : ValidationRequest
    where T4 : ValidationRequest
    where T5 : ValidationRequest
    where T6 : ValidationRequest
{
    public ValidationOrder() : base(typeof(T1), typeof(T2), typeof(T3), typeof(T4), typeof(T5), typeof(T6))
    {
    }
}

public sealed class ValidationOrder<T1, T2, T3, T4, T5, T6, T7> : ValidationOrder
    where T1 : ValidationRequest
    where T2 : ValidationRequest
    where T3 : ValidationRequest
    where T4 : ValidationRequest
    where T5 : ValidationRequest
    where T6 : ValidationRequest
    where T7 : ValidationRequest
{
    public ValidationOrder() : base(typeof(T1), typeof(T2), typeof(T3), typeof(T4), typeof(T5), typeof(T6), typeof(T7))
    {
    }
}

public sealed class ValidationOrder<T1, T2, T3, T4, T5, T6, T7, T8> : ValidationOrder
    where T1 : ValidationRequest
    where T2 : ValidationRequest
    where T3 : ValidationRequest
    where T4 : ValidationRequest
    where T5 : ValidationRequest
    where T6 : ValidationRequest
    where T7 : ValidationRequest
    where T8 : ValidationRequest
{
    public ValidationOrder() : base(typeof(T1), typeof(T2), typeof(T3), typeof(T4), typeof(T5), typeof(T6), typeof(T7), typeof(T8))
    {
    }
}

public sealed class ValidationOrder<T1, T2, T3, T4, T5, T6, T7, T8, T9> : ValidationOrder
    where T1 : ValidationRequest
    where T2 : ValidationRequest
    where T3 : ValidationRequest
    where T4 : ValidationRequest
    where T5 : ValidationRequest
    where T6 : ValidationRequest
    where T7 : ValidationRequest
    where T8 : ValidationRequest
    where T9 : ValidationRequest
{
    public ValidationOrder() : base(typeof(T1), typeof(T2), typeof(T3), typeof(T4), typeof(T5), typeof(T6), typeof(T7), typeof(T8), typeof(T9))
    {
    }
}

public sealed class ValidationOrder<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10> : ValidationOrder
    where T1 : ValidationRequest
    where T2 : ValidationRequest
    where T3 : ValidationRequest
    where T4 : ValidationRequest
    where T5 : ValidationRequest
    where T6 : ValidationRequest
    where T7 : ValidationRequest
    where T8 : ValidationRequest
    where T9 : ValidationRequest
    where T10 : ValidationRequest
{
    public ValidationOrder() : base(typeof(T1), typeof(T2), typeof(T3), typeof(T4), typeof(T5), typeof(T6), typeof(T7), typeof(T8), typeof(T9), typeof(T10))
    {
    }
}
