using DotNetModulith.Abstractions.Results;

namespace DotNetModulith.Api.Infrastructure;

/// <summary>
/// 统一响应写出器：保证 HTTP 200、X-Biz-Code 响应头与响应体三者始终一致
/// </summary>
internal static class ApiResponseWriter
{
    /// <summary>
    /// 以 HTTP 200 写出统一响应，并同步业务码到响应头
    /// </summary>
    /// <param name="context">当前 HTTP 上下文</param>
    /// <param name="response">统一响应体</param>
    /// <param name="ct">取消令牌</param>
    /// <returns>写出任务</returns>
    public static Task WriteAsync(HttpContext context, ApiResponse<object?> response, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(response);

        context.Response.StatusCode = StatusCodes.Status200OK;
        WriteBizCodeHeader(context.Response, response.Code);

        return context.Response.WriteAsJsonAsync(response, ct);
    }

    /// <summary>
    /// 写入业务码响应头，响应已开始发送时跳过以避免写入失败
    /// </summary>
    /// <param name="response">HTTP 响应</param>
    /// <param name="code">业务码</param>
    public static void WriteBizCodeHeader(HttpResponse response, int code)
    {
        ArgumentNullException.ThrowIfNull(response);

        if (response.HasStarted)
            return;

        response.Headers[ApiHeaderNames.BizCode] = ApiHeaderNames.FormatBizCode(code);
    }
}
