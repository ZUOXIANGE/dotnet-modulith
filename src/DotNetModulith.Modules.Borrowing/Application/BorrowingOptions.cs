using System.ComponentModel.DataAnnotations;

namespace DotNetModulith.Modules.Borrowing.Application;

/// <summary>
/// 借阅业务策略配置
/// </summary>
public sealed class BorrowingOptions
{
    public const string SectionName = "Borrowing";

    /// <summary>
    /// 单次续借延长天数
    /// </summary>
    [Range(1, 365)]
    public int RenewalDays { get; set; } = 30;

    /// <summary>
    /// 单条借阅记录允许的最大续借次数
    /// </summary>
    [Range(0, 10)]
    public int MaxRenewalCount { get; set; } = 3;
}
