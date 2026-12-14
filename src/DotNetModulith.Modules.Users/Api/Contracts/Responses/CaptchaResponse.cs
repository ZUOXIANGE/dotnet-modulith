namespace DotNetModulith.Modules.Users.Api.Contracts.Responses;

/// <summary>
/// 图形验证码响应
/// </summary>
/// <param name="CaptchaId">验证码标识</param>
/// <param name="SvgContent">SVG 图形内容</param>
public sealed record CaptchaResponse(string CaptchaId, string SvgContent);
