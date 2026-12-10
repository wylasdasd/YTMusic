using System.Collections.Concurrent;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace AIRouter.Tools.Tooling;

/// <summary>标注工具参数的描述文本（用于自动生成 JSON Schema）。</summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property)]
public sealed class ToolParamAttribute(string description) : Attribute
{
    public string Description { get; } = description;
}

/// <summary>
/// 功能职责：从强类型 record 参数定义自动生成工具 JSON Schema、执行 JsonElement 强类型绑定。
/// 方法群组：Schema 生成、强类型参数反序列化绑定。
/// </summary>
public static class ToolSchemaBinder
{
    private static readonly ConcurrentDictionary<Type, ModelMetadata> MetadataCache = new();
    private static readonly NullabilityInfoContext NullabilityContext = new();

    /// <summary>参数元数据（缓存）。</summary>
    public sealed record ParameterSpec(
        string JsonName,
        Type ParameterType,
        string Description,
        bool IsRequired,
        bool HasDefaultValue,
        object? DefaultValue);

    private sealed record ModelMetadata(
        ConstructorInfo Constructor,
        IReadOnlyList<ParameterSpec> Parameters,
        object CachedDefaultSchema);

    /// <summary>
    /// 功能作用：获取指定强类型参数 <typeparamref name="TArgs"/> 的 JSON Schema 对象（供 OllamaToolDefinition.Parameters 使用）。
    /// 输入：可选的动态描述覆盖字典（例如含运行时配置上限的描述）。
    /// 输出：符合 OpenAI / Ollama function parameters 规范的匿名结构字典。
    /// </summary>
    public static object BuildSchema<TArgs>(IReadOnlyDictionary<string, string>? descriptionOverrides = null) =>
        BuildSchema(typeof(TArgs), descriptionOverrides);

    /// <summary>
    /// 功能作用：按类型获取 JSON Schema 对象。
    /// </summary>
    public static object BuildSchema(Type argsType, IReadOnlyDictionary<string, string>? descriptionOverrides = null)
    {
        var meta = GetMetadata(argsType);
        if (descriptionOverrides is null || descriptionOverrides.Count == 0)
            return meta.CachedDefaultSchema;

        return CreateSchemaObject(meta.Parameters, descriptionOverrides);
    }

    /// <summary>
    /// 功能作用：获取类型上所有声明的参数元数据列表。
    /// </summary>
    public static IReadOnlyList<ParameterSpec> GetParameterSpecs(Type argsType) =>
        GetMetadata(argsType).Parameters;

    /// <summary>
    /// 功能作用：将工具调用的 <see cref="JsonElement"/> 绑定为强类型 <typeparamref name="TArgs"/>（自动应用默认值并校验必填项）。
    /// 输入：JSON 根节点。
    /// 输出：强类型参数实例；缺必填参数时抛 <see cref="ArgumentException"/>。
    /// </summary>
    public static TArgs Bind<TArgs>(JsonElement root) =>
        (TArgs)Bind(typeof(TArgs), root);

    /// <summary>
    /// 功能作用：按类型将 <see cref="JsonElement"/> 绑定为参数实例。
    /// </summary>
    public static object Bind(Type argsType, JsonElement root)
    {
        var meta = GetMetadata(argsType);
        if (meta.Parameters.Count == 0)
            return meta.Constructor.Invoke([]);

        var values = new object?[meta.Parameters.Count];
        for (var i = 0; i < meta.Parameters.Count; i++)
        {
            var spec = meta.Parameters[i];
            values[i] = ReadArgumentValue(root, spec);
        }

        return meta.Constructor.Invoke(values);
    }

    private static object? ReadArgumentValue(JsonElement root, ParameterSpec spec)
    {
        var underlying = Nullable.GetUnderlyingType(spec.ParameterType) ?? spec.ParameterType;
        var hasProp = root.ValueKind == JsonValueKind.Object
                      && root.TryGetProperty(spec.JsonName, out var prop)
                      && prop.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined);

        if (!hasProp)
        {
            if (spec.IsRequired)
                throw new ArgumentException($"参数 {spec.JsonName} 不能为空。");
            return spec.HasDefaultValue ? spec.DefaultValue : GetTypeDefault(spec.ParameterType);
        }

        root.TryGetProperty(spec.JsonName, out var element);
        if (underlying == typeof(string))
        {
            var str = element.ValueKind == JsonValueKind.String ? element.GetString() : null;
            if (spec.IsRequired && string.IsNullOrEmpty(str))
                throw new ArgumentException($"参数 {spec.JsonName} 不能为空。");
            return str ?? (spec.HasDefaultValue ? spec.DefaultValue : null);
        }

        if (underlying == typeof(int))
        {
            if (element.TryGetInt32(out var intVal))
                return intVal;
            return spec.HasDefaultValue ? spec.DefaultValue : GetTypeDefault(spec.ParameterType);
        }

        if (underlying == typeof(bool))
        {
            if (element.ValueKind is JsonValueKind.True or JsonValueKind.False)
                return element.GetBoolean();
            return spec.HasDefaultValue ? spec.DefaultValue : GetTypeDefault(spec.ParameterType);
        }

        if (underlying == typeof(IReadOnlyList<string>) || underlying == typeof(string[]))
        {
            if (element.ValueKind == JsonValueKind.Array)
            {
                var arr = element.EnumerateArray()
                    .Where(item => item.ValueKind == JsonValueKind.String)
                    .Select(item => item.GetString() ?? string.Empty)
                    .ToArray();
                return arr;
            }

            return Array.Empty<string>();
        }

        if (underlying.IsGenericType && underlying.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
        {
            var elemType = underlying.GetGenericArguments()[0];
            if (element.ValueKind != JsonValueKind.Array)
                return Array.CreateInstance(elemType, 0);

            var items = element.EnumerateArray()
                .Where(item => item.ValueKind == JsonValueKind.Object)
                .Select(item => Bind(elemType, item))
                .ToArray();
            var listType = typeof(List<>).MakeGenericType(elemType);
            var list = Activator.CreateInstance(listType)!;
            var add = listType.GetMethod("Add")!;
            foreach (var item in items)
                add.Invoke(list, new[] { item });
            return list;
        }

        return spec.HasDefaultValue ? spec.DefaultValue : GetTypeDefault(spec.ParameterType);
    }

    private static object? GetTypeDefault(Type type) =>
        type.IsValueType ? Activator.CreateInstance(type) : null;

    private static ModelMetadata GetMetadata(Type argsType) =>
        MetadataCache.GetOrAdd(argsType, static type =>
        {
            var ctor = type.GetConstructors().OrderByDescending(c => c.GetParameters().Length).First();
            var parameters = ctor.GetParameters();
            var specs = new List<ParameterSpec>(parameters.Length);

            foreach (var param in parameters)
            {
                var prop = type.GetProperty(param.Name!, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
                var jsonName = ToSnakeCase(param.Name ?? string.Empty);
                var desc = param.GetCustomAttribute<ToolParamAttribute>()?.Description
                           ?? prop?.GetCustomAttribute<ToolParamAttribute>()?.Description
                           ?? string.Empty;
                var isNullable = IsNullableParameter(param);
                var isRequired = !param.HasDefaultValue && !isNullable;

                specs.Add(new ParameterSpec(
                    jsonName,
                    param.ParameterType,
                    desc,
                    isRequired,
                    param.HasDefaultValue,
                    param.HasDefaultValue ? param.DefaultValue : null));
            }

            var defaultSchema = CreateSchemaObject(specs, null);
            return new ModelMetadata(ctor, specs, defaultSchema);
        });

    private static bool IsNullableParameter(ParameterInfo param)
    {
        if (Nullable.GetUnderlyingType(param.ParameterType) is not null)
            return true;
        if (param.ParameterType.IsValueType)
            return false;

        lock (NullabilityContext)
        {
            return NullabilityContext.Create(param).ReadState == NullabilityState.Nullable;
        }
    }

    private static object CreateSchemaObject(
        IReadOnlyList<ParameterSpec> specs,
        IReadOnlyDictionary<string, string>? descriptionOverrides)
    {
        var properties = new Dictionary<string, object>(specs.Count, StringComparer.Ordinal);
        var required = new List<string>();

        foreach (var spec in specs)
        {
            var description = descriptionOverrides is not null
                              && descriptionOverrides.TryGetValue(spec.JsonName, out var customDesc)
                ? customDesc
                : spec.Description;

            var underlying = Nullable.GetUnderlyingType(spec.ParameterType) ?? spec.ParameterType;
            if (underlying == typeof(IReadOnlyList<string>) || underlying == typeof(string[]))
            {
                properties[spec.JsonName] = new
                {
                    type = "array",
                    items = new { type = "string" },
                    description
                };
            }
            else if (underlying.IsGenericType && underlying.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
            {
                var elemType = underlying.GetGenericArguments()[0];
                var nestedSpecs = GetParameterSpecs(elemType);
                var nestedProps = new Dictionary<string, object>(StringComparer.Ordinal);
                foreach (var n in nestedSpecs)
                {
                    var nu = Nullable.GetUnderlyingType(n.ParameterType) ?? n.ParameterType;
                    var jsonType = nu == typeof(int) ? "integer" : nu == typeof(bool) ? "boolean" : "string";
                    nestedProps[n.JsonName] = new { type = jsonType, description = n.Description };
                }

                properties[spec.JsonName] = new
                {
                    type = "array",
                    items = new { type = "object", properties = nestedProps },
                    description
                };
            }
            else
            {
                var jsonType = underlying == typeof(int)
                    ? "integer"
                    : underlying == typeof(bool)
                        ? "boolean"
                        : "string";
                properties[spec.JsonName] = new
                {
                    type = jsonType,
                    description
                };
            }

            if (spec.IsRequired)
                required.Add(spec.JsonName);
        }

        if (required.Count == 0)
        {
            return new
            {
                type = "object",
                properties
            };
        }

        return new
        {
            type = "object",
            properties,
            required = required.ToArray()
        };
    }

    /// <summary>将 PascalCase / camelCase 转为 snake_case（如 MaxResults -> max_results）。</summary>
    public static string ToSnakeCase(string name)
    {
        if (string.IsNullOrEmpty(name))
            return string.Empty;

        var sb = new StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c))
            {
                if (i > 0)
                    sb.Append('_');
                sb.Append(char.ToLowerInvariant(c));
            }
            else
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }
}
