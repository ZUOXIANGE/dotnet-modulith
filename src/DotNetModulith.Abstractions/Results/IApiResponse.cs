namespace DotNetModulith.Abstractions.Results;

/// <summary>
/// 统一响应的非泛型视图，供过滤器、中间件等横切设施读取业务码而无需关心 Data 的具体类型
/// </summary>
public interface IApiResponse
{
    /// <summary>
    /// 提示信息
    /// </summary>
    string Msg { get; }

    /// <summary>
    /// 业务码
    /// </summary>
    int Code { get; }
}
