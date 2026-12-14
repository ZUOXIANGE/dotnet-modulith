using System.Globalization;

namespace DotNetModulith.Abstractions.Results;

/// <summary>
/// 统一响应使用的 HTTP 头名称
/// </summary>
public static class ApiHeaderNames
{
    /// <summary>
    /// 业务码响应头，值与响应体的 code 完全一致，便于网关、边车与应用日志在不解析响应体的情况下判定业务结果
    /// </summary>
    public const string BizCode = "X-Biz-Code";

    /// <summary>
    /// 把业务码格式化为响应头取值，保证各出口使用同一份不变文化格式
    /// </summary>
    /// <param name="code">业务码</param>
    /// <returns>响应头取值</returns>
    public static string FormatBizCode(int code) => code.ToString(CultureInfo.InvariantCulture);
}
