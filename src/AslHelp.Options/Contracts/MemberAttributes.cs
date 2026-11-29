using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Reflection;
using System.Text.Json.Serialization.Metadata;

namespace AslHelp.Options.Contracts;

/// <summary>
///     The attributes of one option: those of its property or field, inherited ones included, and those of the
///     constructor parameter it binds through, such as <c>[Range]</c> on a record parameter.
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
        // Attribute.GetCustomAttributes reads the attributes of the overridden properties in the base types, which
        // MemberInfo.GetCustomAttributes doesn't do for a property.
        var onMember = property.AttributeProvider is MemberInfo member
            ? Attribute.GetCustomAttributes(member, attributeType, inherit: true)
            : [];

        var onParameter = property.AssociatedParameter?.AttributeProvider is ParameterInfo parameter
            ? Attribute.GetCustomAttributes(parameter, attributeType, inherit: true)
            : [];

        return onMember.Concat(onParameter);
    }
}
