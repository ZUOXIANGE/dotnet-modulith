using DotNetModulith.Abstractions.Results;
using DotNetModulith.Api.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace DotNetModulith.Api.Filters;

/// <summary>
/// 把统一响应体中的业务码同步写入 X-Biz-Code 响应头，
/// 使网关与边车无需解析响应体即可判定业务结果
/// </summary>
public sealed class BizCodeHeaderFilter : IAlwaysRunResultFilter
{
    /// <summary>
    /// 在响应写出前同步业务码
    /// </summary>
    /// <param name="context">结果执行上下文</param>
    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.Result is ObjectResult { Value: IApiResponse response })
            ApiResponseWriter.WriteBizCodeHeader(context.HttpContext.Response, response.Code);
    }

    /// <summary>
    /// 结果执行完成后无额外处理
    /// </summary>
    /// <param name="context">结果执行上下文</param>
    public void OnResultExecuted(ResultExecutedContext context)
    {
    }
}
