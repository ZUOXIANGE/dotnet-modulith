namespace DotNetModulith.Abstractions.Exceptions;

using Results;

/// <summary>
/// 业务异常，可在应用层/领域层直接抛出并由全局异常处理统一转换为 API 响应。
/// 统一响应契约恒为 HTTP 200，业务结果由 <see cref="Code"/> 表达，因此不携带 HTTP 状态码。
/// </summary>
public sealed class BusinessException : Exception
{
    /// <summary>
    /// 业务码（响应体中的 code 字段）
    /// </summary>
    public int Code { get; }

    /// <summary>
    /// 附加业务数据（响应体中的 data 字段）
    /// </summary>
    public object? Payload { get; }

    public BusinessException(
        string message,
        int code = ApiCodes.Common.ValidationFailed,
        object? payload = null,
        Exception? innerException = null)
        : base(message, innerException)
    {
        Code = code;
        Payload = payload;
    }
}
