using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace CommonHelp;

/// <summary>
/// 功能职责：通用 HTTP 请求服务接口。统一支持强类型 JSON、字符串、表单与原始 <see cref="HttpContent"/>，以 <see cref="HttpResult{T}"/> 保留状态码与错误详情；原始流式响应走 <see cref="SendRawAsync"/>。
/// 方法群组：核心发送、快捷 JSON/字符串/表单请求、仅状态码、原始响应。
/// </summary>
public interface IHttpService
{
    /// <summary>
    /// 功能作用：发送 HTTP 请求并将响应反序列化为 <typeparamref name="TResponse"/>（<see cref="string"/> 直接返回正文）。非 2xx、超时、网络或反序列化失败均封装为失败的 <see cref="HttpResult{T}"/>；调用方取消则抛出 <see cref="OperationCanceledException"/>。
    /// </summary>
    /// <param name="method">HTTP 方法。</param>
    /// <param name="url">请求地址。</param>
    /// <param name="content">可选请求体；本方法会随请求一并释放。</param>
    /// <param name="configure">发送前自定义请求（如请求头、HTTP 版本）。</param>
    /// <param name="timeout">单次超时；null 时使用实例默认超时。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>含状态码、结果或错误信息的 <see cref="HttpResult{T}"/>。</returns>
    /// <remarks>异步：可等待。</remarks>
    [RequiresDynamicCode("JSON 反序列化可能依赖无法静态分析的类型；Native AOT 请使用 JsonTypeInfo 重载。")]
    [RequiresUnreferencedCode("JSON 反序列化可能依赖无法静态分析的类型；Trim/AOT 请使用 JsonTypeInfo 重载。")]
    Task<HttpResult<TResponse>> SendAsync<TResponse>(
        HttpMethod method,
        string url,
        HttpContent? content = null,
        Action<HttpRequestMessage>? configure = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 功能作用：发送 HTTP 请求并使用源生成元数据反序列化响应（AOT / Trim 安全）。
    /// </summary>
    /// <param name="method">HTTP 方法。</param>
    /// <param name="url">请求地址。</param>
    /// <param name="responseTypeInfo">响应类型的源生成 JSON 元数据。</param>
    /// <param name="content">可选请求体；本方法会随请求一并释放。</param>
    /// <param name="configure">发送前自定义请求。</param>
    /// <param name="timeout">单次超时；null 时使用实例默认超时。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>含状态码、结果或错误信息的 <see cref="HttpResult{T}"/>。</returns>
    /// <remarks>异步：可等待。</remarks>
    Task<HttpResult<TResponse>> SendAsync<TResponse>(
        HttpMethod method,
        string url,
        JsonTypeInfo<TResponse> responseTypeInfo,
        HttpContent? content = null,
        Action<HttpRequestMessage>? configure = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 功能作用：发送 GET 请求并反序列化响应。
    /// </summary>
    /// <param name="url">请求地址。</param>
    /// <param name="configure">发送前自定义请求。</param>
    /// <param name="timeout">单次超时。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>包含状态码与反序列化结果的 <see cref="HttpResult{T}"/>。</returns>
    /// <remarks>异步：可等待。</remarks>
    [RequiresDynamicCode("JSON 反序列化可能依赖无法静态分析的类型；Native AOT 请使用 JsonTypeInfo 重载。")]
    [RequiresUnreferencedCode("JSON 反序列化可能依赖无法静态分析的类型；Trim/AOT 请使用 JsonTypeInfo 重载。")]
    Task<HttpResult<TResponse>> GetAsync<TResponse>(
        string url,
        Action<HttpRequestMessage>? configure = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 功能作用：发送 GET 请求并使用源生成元数据反序列化响应（AOT / Trim 安全）。
    /// </summary>
    /// <param name="url">请求地址。</param>
    /// <param name="responseTypeInfo">响应类型的源生成 JSON 元数据。</param>
    /// <param name="configure">发送前自定义请求。</param>
    /// <param name="timeout">单次超时。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>包含状态码与反序列化结果的 <see cref="HttpResult{T}"/>。</returns>
    /// <remarks>异步：可等待。</remarks>
    Task<HttpResult<TResponse>> GetAsync<TResponse>(
        string url,
        JsonTypeInfo<TResponse> responseTypeInfo,
        Action<HttpRequestMessage>? configure = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 功能作用：发送 DELETE 请求并反序列化响应。
    /// </summary>
    /// <param name="url">请求地址。</param>
    /// <param name="configure">发送前自定义请求。</param>
    /// <param name="timeout">单次超时。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>包含状态码与反序列化结果的 <see cref="HttpResult{T}"/>。</returns>
    /// <remarks>异步：可等待。</remarks>
    [RequiresDynamicCode("JSON 反序列化可能依赖无法静态分析的类型；Native AOT 请使用 JsonTypeInfo 重载。")]
    [RequiresUnreferencedCode("JSON 反序列化可能依赖无法静态分析的类型；Trim/AOT 请使用 JsonTypeInfo 重载。")]
    Task<HttpResult<TResponse>> DeleteAsync<TResponse>(
        string url,
        Action<HttpRequestMessage>? configure = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 功能作用：将强类型对象序列化为紧凑 UTF-8 JSON 后发送 POST 并反序列化响应。
    /// </summary>
    /// <param name="url">请求地址。</param>
    /// <param name="body">请求对象。</param>
    /// <param name="configure">发送前自定义请求。</param>
    /// <param name="timeout">单次超时。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>包含状态码与反序列化结果的 <see cref="HttpResult{T}"/>。</returns>
    /// <remarks>异步：可等待。</remarks>
    [RequiresDynamicCode("JSON 序列化/反序列化可能依赖无法静态分析的类型；Native AOT 请使用 JsonTypeInfo 重载。")]
    [RequiresUnreferencedCode("JSON 序列化/反序列化可能依赖无法静态分析的类型；Trim/AOT 请使用 JsonTypeInfo 重载。")]
    Task<HttpResult<TResponse>> PostJsonAsync<TRequest, TResponse>(
        string url,
        TRequest body,
        Action<HttpRequestMessage>? configure = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 功能作用：使用源生成元数据发送强类型 JSON POST 并反序列化响应（AOT / Trim 安全）。
    /// </summary>
    /// <param name="url">请求地址。</param>
    /// <param name="body">请求对象。</param>
    /// <param name="requestTypeInfo">请求类型的源生成 JSON 元数据。</param>
    /// <param name="responseTypeInfo">响应类型的源生成 JSON 元数据。</param>
    /// <param name="configure">发送前自定义请求。</param>
    /// <param name="timeout">单次超时。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>包含状态码与反序列化结果的 <see cref="HttpResult{T}"/>。</returns>
    /// <remarks>异步：可等待。</remarks>
    Task<HttpResult<TResponse>> PostJsonAsync<TRequest, TResponse>(
        string url,
        TRequest body,
        JsonTypeInfo<TRequest> requestTypeInfo,
        JsonTypeInfo<TResponse> responseTypeInfo,
        Action<HttpRequestMessage>? configure = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 功能作用：将强类型对象序列化为紧凑 UTF-8 JSON 后发送 PUT 并反序列化响应。
    /// </summary>
    /// <param name="url">请求地址。</param>
    /// <param name="body">请求对象。</param>
    /// <param name="configure">发送前自定义请求。</param>
    /// <param name="timeout">单次超时。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>包含状态码与反序列化结果的 <see cref="HttpResult{T}"/>。</returns>
    /// <remarks>异步：可等待。</remarks>
    [RequiresDynamicCode("JSON 序列化/反序列化可能依赖无法静态分析的类型；Native AOT 请使用 JsonTypeInfo 重载。")]
    [RequiresUnreferencedCode("JSON 序列化/反序列化可能依赖无法静态分析的类型；Trim/AOT 请使用 JsonTypeInfo 重载。")]
    Task<HttpResult<TResponse>> PutJsonAsync<TRequest, TResponse>(
        string url,
        TRequest body,
        Action<HttpRequestMessage>? configure = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 功能作用：将强类型对象序列化为紧凑 UTF-8 JSON 后发送 PATCH 并反序列化响应。
    /// </summary>
    /// <param name="url">请求地址。</param>
    /// <param name="body">请求对象。</param>
    /// <param name="configure">发送前自定义请求。</param>
    /// <param name="timeout">单次超时。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>包含状态码与反序列化结果的 <see cref="HttpResult{T}"/>。</returns>
    /// <remarks>异步：可等待。</remarks>
    [RequiresDynamicCode("JSON 序列化/反序列化可能依赖无法静态分析的类型；Native AOT 请使用 JsonTypeInfo 重载。")]
    [RequiresUnreferencedCode("JSON 序列化/反序列化可能依赖无法静态分析的类型；Trim/AOT 请使用 JsonTypeInfo 重载。")]
    Task<HttpResult<TResponse>> PatchJsonAsync<TRequest, TResponse>(
        string url,
        TRequest body,
        Action<HttpRequestMessage>? configure = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 功能作用：发送字符串请求体 POST（默认 application/json）并反序列化响应。
    /// </summary>
    /// <param name="url">请求地址。</param>
    /// <param name="body">请求体文本。</param>
    /// <param name="mediaType">媒体类型，默认 application/json。</param>
    /// <param name="configure">发送前自定义请求。</param>
    /// <param name="timeout">单次超时。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>包含状态码与反序列化结果的 <see cref="HttpResult{T}"/>。</returns>
    /// <remarks>异步：可等待。</remarks>
    [RequiresDynamicCode("JSON 反序列化可能依赖无法静态分析的类型；Native AOT 请使用 JsonTypeInfo 重载。")]
    [RequiresUnreferencedCode("JSON 反序列化可能依赖无法静态分析的类型；Trim/AOT 请使用 JsonTypeInfo 重载。")]
    Task<HttpResult<TResponse>> PostStringAsync<TResponse>(
        string url,
        string body,
        string mediaType = "application/json",
        Action<HttpRequestMessage>? configure = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 功能作用：发送 application/x-www-form-urlencoded 表单 POST 并反序列化响应。
    /// </summary>
    /// <param name="url">请求地址。</param>
    /// <param name="formData">表单键值对。</param>
    /// <param name="configure">发送前自定义请求。</param>
    /// <param name="timeout">单次超时。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>包含状态码与反序列化结果的 <see cref="HttpResult{T}"/>。</returns>
    /// <remarks>异步：可等待。</remarks>
    [RequiresDynamicCode("JSON 反序列化可能依赖无法静态分析的类型；Native AOT 请使用 JsonTypeInfo 重载。")]
    [RequiresUnreferencedCode("JSON 反序列化可能依赖无法静态分析的类型；Trim/AOT 请使用 JsonTypeInfo 重载。")]
    Task<HttpResult<TResponse>> PostFormAsync<TResponse>(
        string url,
        IEnumerable<KeyValuePair<string, string?>> formData,
        Action<HttpRequestMessage>? configure = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 功能作用：发送请求并仅返回 HTTP 状态码；网络/超时异常直接抛出。
    /// </summary>
    /// <param name="method">HTTP 方法。</param>
    /// <param name="url">请求地址。</param>
    /// <param name="content">可选请求体；本方法会随请求一并释放。</param>
    /// <param name="configure">发送前自定义请求。</param>
    /// <param name="timeout">单次超时。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>HTTP 状态码。</returns>
    /// <remarks>异步：可等待。</remarks>
    Task<int> SendStatusAsync(
        HttpMethod method,
        string url,
        HttpContent? content = null,
        Action<HttpRequestMessage>? configure = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 功能作用：发送原始请求并返回未经处理的 <see cref="HttpResponseMessage"/>（不吞异常、不反序列化）；响应由调用方释放。
    /// </summary>
    /// <param name="method">HTTP 方法。</param>
    /// <param name="url">请求地址。</param>
    /// <param name="content">可选请求体；随请求释放。</param>
    /// <param name="configure">发送前自定义请求。</param>
    /// <param name="timeout">单次超时。</param>
    /// <param name="completionOption">完成选项（流式响应传 <see cref="HttpCompletionOption.ResponseHeadersRead"/>）。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>未经处理的 HTTP 响应。</returns>
    /// <remarks>异步：可等待。</remarks>
    Task<HttpResponseMessage> SendRawAsync(
        HttpMethod method,
        string url,
        HttpContent? content = null,
        Action<HttpRequestMessage>? configure = null,
        TimeSpan? timeout = null,
        HttpCompletionOption completionOption = HttpCompletionOption.ResponseContentRead,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// 功能职责：通用 HTTP 请求客户端，实现 <see cref="IHttpService"/>。同时支持直接注入 <see cref="HttpClient"/> 与 <see cref="IHttpClientFactory"/>（可选命名客户端），不依赖日志框架，不做隐式重试（瞬时重试见 <see cref="HttpTransportHelp"/>）。
/// 方法群组：核心发送、快捷 JSON/字符串/表单请求、仅状态码、原始响应。
/// </summary>
public class RequestHelp : IHttpService
{
    /// <summary>未指定超时时的默认请求超时（30 秒）。</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

    private readonly Func<HttpClient> _clientProvider;
    private readonly JsonSerializerOptions _serializeOptions;
    private readonly JsonSerializerOptions _deserializeOptions;
    private readonly TimeSpan _defaultTimeout;

    /// <summary>
    /// 功能作用：使用调用方提供的 <see cref="HttpClient"/> 创建请求客户端。
    /// </summary>
    /// <param name="httpClient">共享的 <see cref="HttpClient"/> 实例。</param>
    /// <param name="serializeOptions">请求序列化选项；null 时使用紧凑无转义选项。</param>
    /// <param name="deserializeOptions">响应反序列化选项；null 时使用容错反序列化选项。</param>
    /// <param name="defaultTimeout">默认单次请求超时；null 时为 30 秒。</param>
    public RequestHelp(
        HttpClient httpClient,
        JsonSerializerOptions? serializeOptions = null,
        JsonSerializerOptions? deserializeOptions = null,
        TimeSpan? defaultTimeout = null)
        : this(
            () => httpClient ?? throw new ArgumentNullException(nameof(httpClient)),
            serializeOptions,
            deserializeOptions,
            defaultTimeout)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
    }

    /// <summary>
    /// 功能作用：使用 <see cref="IHttpClientFactory"/> 创建请求客户端（支持默认或命名客户端）。
    /// </summary>
    /// <param name="httpClientFactory">HTTP 客户端工厂。</param>
    /// <param name="clientName">命名客户端名称；null 或空白时使用默认客户端。</param>
    /// <param name="serializeOptions">请求序列化选项；null 时使用紧凑无转义选项。</param>
    /// <param name="deserializeOptions">响应反序列化选项；null 时使用容错反序列化选项。</param>
    /// <param name="defaultTimeout">默认单次请求超时；null 时为 30 秒。</param>
    public RequestHelp(
        IHttpClientFactory httpClientFactory,
        string? clientName = null,
        JsonSerializerOptions? serializeOptions = null,
        JsonSerializerOptions? deserializeOptions = null,
        TimeSpan? defaultTimeout = null)
        : this(
            string.IsNullOrWhiteSpace(clientName)
                ? () => httpClientFactory.CreateClient()
                : () => httpClientFactory.CreateClient(clientName),
            serializeOptions,
            deserializeOptions,
            defaultTimeout)
    {
        ArgumentNullException.ThrowIfNull(httpClientFactory);
    }

    private RequestHelp(
        Func<HttpClient> clientProvider,
        JsonSerializerOptions? serializeOptions,
        JsonSerializerOptions? deserializeOptions,
        TimeSpan? defaultTimeout)
    {
        if (defaultTimeout is { } t && t <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(defaultTimeout), "超时必须大于 0。");

        _clientProvider = clientProvider;
        _serializeOptions = serializeOptions ?? JsonExtensions.CompactRelaxedOptions;
        _deserializeOptions = deserializeOptions ?? JsonExtensions.LenientDeserializeOptions;
        _defaultTimeout = defaultTimeout ?? DefaultTimeout;
    }

    /// <inheritdoc />
    [RequiresDynamicCode("JSON 反序列化可能依赖无法静态分析的类型；Native AOT 请使用 JsonTypeInfo 重载。")]
    [RequiresUnreferencedCode("JSON 反序列化可能依赖无法静态分析的类型；Trim/AOT 请使用 JsonTypeInfo 重载。")]
    public virtual Task<HttpResult<TResponse>> SendAsync<TResponse>(
        HttpMethod method,
        string url,
        HttpContent? content = null,
        Action<HttpRequestMessage>? configure = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default) =>
        SendAndDecodeCoreAsync(
            method,
            url,
            content,
            configure,
            timeout,
            text => JsonSerializer.Deserialize<TResponse>(text, _deserializeOptions),
            cancellationToken);

    /// <inheritdoc />
    public virtual Task<HttpResult<TResponse>> SendAsync<TResponse>(
        HttpMethod method,
        string url,
        JsonTypeInfo<TResponse> responseTypeInfo,
        HttpContent? content = null,
        Action<HttpRequestMessage>? configure = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(responseTypeInfo);
        return SendAndDecodeCoreAsync(
            method,
            url,
            content,
            configure,
            timeout,
            text => JsonSerializer.Deserialize(text, responseTypeInfo),
            cancellationToken);
    }

    /// <inheritdoc />
    [RequiresDynamicCode("JSON 反序列化可能依赖无法静态分析的类型；Native AOT 请使用 JsonTypeInfo 重载。")]
    [RequiresUnreferencedCode("JSON 反序列化可能依赖无法静态分析的类型；Trim/AOT 请使用 JsonTypeInfo 重载。")]
    public Task<HttpResult<TResponse>> GetAsync<TResponse>(
        string url,
        Action<HttpRequestMessage>? configure = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default) =>
        SendAsync<TResponse>(HttpMethod.Get, url, null, configure, timeout, cancellationToken);

    /// <inheritdoc />
    public Task<HttpResult<TResponse>> GetAsync<TResponse>(
        string url,
        JsonTypeInfo<TResponse> responseTypeInfo,
        Action<HttpRequestMessage>? configure = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Get, url, responseTypeInfo, null, configure, timeout, cancellationToken);

    /// <inheritdoc />
    [RequiresDynamicCode("JSON 反序列化可能依赖无法静态分析的类型；Native AOT 请使用 JsonTypeInfo 重载。")]
    [RequiresUnreferencedCode("JSON 反序列化可能依赖无法静态分析的类型；Trim/AOT 请使用 JsonTypeInfo 重载。")]
    public Task<HttpResult<TResponse>> DeleteAsync<TResponse>(
        string url,
        Action<HttpRequestMessage>? configure = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default) =>
        SendAsync<TResponse>(HttpMethod.Delete, url, null, configure, timeout, cancellationToken);

    /// <inheritdoc />
    [RequiresDynamicCode("JSON 序列化/反序列化可能依赖无法静态分析的类型；Native AOT 请使用 JsonTypeInfo 重载。")]
    [RequiresUnreferencedCode("JSON 序列化/反序列化可能依赖无法静态分析的类型；Trim/AOT 请使用 JsonTypeInfo 重载。")]
    public Task<HttpResult<TResponse>> PostJsonAsync<TRequest, TResponse>(
        string url,
        TRequest body,
        Action<HttpRequestMessage>? configure = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default) =>
        SendAsync<TResponse>(HttpMethod.Post, url, CreateJsonContent(body), configure, timeout, cancellationToken);

    /// <inheritdoc />
    public Task<HttpResult<TResponse>> PostJsonAsync<TRequest, TResponse>(
        string url,
        TRequest body,
        JsonTypeInfo<TRequest> requestTypeInfo,
        JsonTypeInfo<TResponse> responseTypeInfo,
        Action<HttpRequestMessage>? configure = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(requestTypeInfo);
        return SendAsync(
            HttpMethod.Post,
            url,
            responseTypeInfo,
            HttpTransportHelp.CreateJsonContent(body, requestTypeInfo),
            configure,
            timeout,
            cancellationToken);
    }

    /// <inheritdoc />
    [RequiresDynamicCode("JSON 序列化/反序列化可能依赖无法静态分析的类型；Native AOT 请使用 JsonTypeInfo 重载。")]
    [RequiresUnreferencedCode("JSON 序列化/反序列化可能依赖无法静态分析的类型；Trim/AOT 请使用 JsonTypeInfo 重载。")]
    public Task<HttpResult<TResponse>> PutJsonAsync<TRequest, TResponse>(
        string url,
        TRequest body,
        Action<HttpRequestMessage>? configure = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default) =>
        SendAsync<TResponse>(HttpMethod.Put, url, CreateJsonContent(body), configure, timeout, cancellationToken);

    /// <inheritdoc />
    [RequiresDynamicCode("JSON 序列化/反序列化可能依赖无法静态分析的类型；Native AOT 请使用 JsonTypeInfo 重载。")]
    [RequiresUnreferencedCode("JSON 序列化/反序列化可能依赖无法静态分析的类型；Trim/AOT 请使用 JsonTypeInfo 重载。")]
    public Task<HttpResult<TResponse>> PatchJsonAsync<TRequest, TResponse>(
        string url,
        TRequest body,
        Action<HttpRequestMessage>? configure = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default) =>
        SendAsync<TResponse>(HttpMethod.Patch, url, CreateJsonContent(body), configure, timeout, cancellationToken);

    /// <inheritdoc />
    [RequiresDynamicCode("JSON 反序列化可能依赖无法静态分析的类型；Native AOT 请使用 JsonTypeInfo 重载。")]
    [RequiresUnreferencedCode("JSON 反序列化可能依赖无法静态分析的类型；Trim/AOT 请使用 JsonTypeInfo 重载。")]
    public Task<HttpResult<TResponse>> PostStringAsync<TResponse>(
        string url,
        string body,
        string mediaType = "application/json",
        Action<HttpRequestMessage>? configure = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default) =>
        SendAsync<TResponse>(
            HttpMethod.Post,
            url,
            new StringContent(body ?? string.Empty, Encoding.UTF8, mediaType),
            configure,
            timeout,
            cancellationToken);

    /// <inheritdoc />
    [RequiresDynamicCode("JSON 反序列化可能依赖无法静态分析的类型；Native AOT 请使用 JsonTypeInfo 重载。")]
    [RequiresUnreferencedCode("JSON 反序列化可能依赖无法静态分析的类型；Trim/AOT 请使用 JsonTypeInfo 重载。")]
    public Task<HttpResult<TResponse>> PostFormAsync<TResponse>(
        string url,
        IEnumerable<KeyValuePair<string, string?>> formData,
        Action<HttpRequestMessage>? configure = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(formData);
        return SendAsync<TResponse>(
            HttpMethod.Post,
            url,
            new FormUrlEncodedContent(formData),
            configure,
            timeout,
            cancellationToken);
    }

    /// <inheritdoc />
    public virtual async Task<int> SendStatusAsync(
        HttpMethod method,
        string url,
        HttpContent? content = null,
        Action<HttpRequestMessage>? configure = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        using var response = await SendRawAsync(
            method,
            url,
            content,
            configure,
            timeout,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);
        return (int)response.StatusCode;
    }

    /// <inheritdoc />
    public virtual async Task<HttpResponseMessage> SendRawAsync(
        HttpMethod method,
        string url,
        HttpContent? content = null,
        Action<HttpRequestMessage>? configure = null,
        TimeSpan? timeout = null,
        HttpCompletionOption completionOption = HttpCompletionOption.ResponseContentRead,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentException.ThrowIfNullOrWhiteSpace(url);

        var effectiveTimeout = ResolveTimeout(timeout);
        using var request = new HttpRequestMessage(method, url) { Content = content };
        configure?.Invoke(request);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(effectiveTimeout);

        return await _clientProvider().SendAsync(request, completionOption, cts.Token).ConfigureAwait(false);
    }

    private async Task<HttpResult<TResponse>> SendAndDecodeCoreAsync<TResponse>(
        HttpMethod method,
        string url,
        HttpContent? content,
        Action<HttpRequestMessage>? configure,
        TimeSpan? timeout,
        Func<string, TResponse?> deserialize,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentException.ThrowIfNullOrWhiteSpace(url);

        var effectiveTimeout = ResolveTimeout(timeout);
        using var request = new HttpRequestMessage(method, url) { Content = content };
        configure?.Invoke(request);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(effectiveTimeout);

        try
        {
            using var response = await _clientProvider().SendAsync(request, cts.Token).ConfigureAwait(false);
            var statusCode = (int)response.StatusCode;
            var body = await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                var detail = HttpErrorHelp.TryExtractMessage(body);
                var error = !string.IsNullOrWhiteSpace(detail)
                    ? detail
                    : !string.IsNullOrWhiteSpace(body)
                        ? body.Trim()
                        : response.ReasonPhrase ?? $"HTTP {statusCode}";
                return HttpResult<TResponse>.Fail(error, statusCode);
            }

            if (typeof(TResponse) == typeof(string))
                return HttpResult<TResponse>.Ok((TResponse)(object)body, statusCode);

            if (string.IsNullOrWhiteSpace(body))
                return HttpResult<TResponse>.Ok(default!, statusCode);

            var value = deserialize(body);
            return HttpResult<TResponse>.Ok(value!, statusCode);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return HttpResult<TResponse>.Fail($"请求超时（{effectiveTimeout.TotalSeconds:0.#}s）。", 408);
        }
        catch (HttpRequestException ex)
        {
            return HttpResult<TResponse>.Fail(
                HttpErrorHelp.FormatExceptionChain(ex),
                (int?)ex.StatusCode ?? 0);
        }
        catch (JsonException ex)
        {
            return HttpResult<TResponse>.Fail($"响应 JSON 解析失败：{ex.Message}", 500);
        }
    }

    [RequiresDynamicCode("JSON 序列化可能依赖无法静态分析的类型；Native AOT 请使用 JsonTypeInfo 重载。")]
    [RequiresUnreferencedCode("JSON 序列化可能依赖无法静态分析的类型；Trim/AOT 请使用 JsonTypeInfo 重载。")]
    private ByteArrayContent CreateJsonContent<TRequest>(TRequest body) =>
        HttpTransportHelp.CreateJsonByteContent(JsonSerializer.SerializeToUtf8Bytes(body, _serializeOptions));

    private TimeSpan ResolveTimeout(TimeSpan? timeout)
    {
        if (timeout is null)
            return _defaultTimeout;
        if (timeout.Value <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(timeout), "超时必须大于 0。");
        return timeout.Value;
    }
}
