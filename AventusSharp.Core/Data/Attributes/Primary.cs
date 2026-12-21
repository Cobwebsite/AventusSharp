using System;

namespace AventusSharp.Data.Attributes;

[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
public class Primary : Attribute
{
    public int Order { get; set; }
}
