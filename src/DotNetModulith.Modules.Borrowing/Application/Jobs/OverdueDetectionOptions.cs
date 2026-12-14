using System.ComponentModel.DataAnnotations;

namespace DotNetModulith.Modules.Borrowing.Application.Jobs;

public sealed class OverdueDetectionOptions
{
    public const string SectionName = "OverdueDetection";

    /// <summary>
    /// 单次扫描处理的逾期记录上限
    /// </summary>
    [Range(1, 1000)]
    public int BatchSize { get; set; } = 100;
}
