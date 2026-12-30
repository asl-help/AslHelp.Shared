using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Reflection;
using System.Text.Json.Serialization.Metadata;

namespace AslHelp.Options.Contracts;

/// <summary>
///     Provides the attributes of an option, from its property or field and from the constructor parameter it binds
///     through.
/// </summary>
internal readonly struct MemberAttributes(JsonPropertyInfo property)
{
    public IReadOnlyList<TAttribute> Get<TAttribute>()
        where TAttribute : Attribute
    {
        return [.. GetAll(typeof(TAttribute)).Cast<TAttribute>()];
    }

    public TAttribute? Find<TAttribute>()
        where TAttribute : Attribute
    {
        return GetAll(typeof(TAttribute)).Cast<TAttribute>().FirstOrDefault();
    }

    public IReadOnlyList<ValidationAttribute> GetValidation()
    {
        return Get<ValidationAttribute>();
    }

    private IEnumerable<Attribute> GetAll(Type attributeType)
    {
        // Reads through `Attribute`, because `MemberInfo.GetCustomAttributes` skips the attributes of overridden properties.
        var onMember = property.AttributeProvider is MemberInfo member
            ? Attribute.GetCustomAttributes(member, attributeType, inherit: true)
            : [];

        var onParameter = property.AssociatedParameter?.AttributeProvider is ParameterInfo parameter
            ? Attribute.GetCustomAttributes(parameter, attributeType, inherit: true)
            : [];

        return onMember.Concat(onParameter);
    }
}
