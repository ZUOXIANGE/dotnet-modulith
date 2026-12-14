using DotNetCore.CAP;
using DotNetModulith.Abstractions.Events;
using DotNetModulith.Modules.Books.Application;
using DotNetModulith.Modules.Borrowing.Domain;
using DotNetModulith.Modules.Borrowing.Infrastructure;
using DotNetModulith.Modules.Members.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TickerQ.Utilities.Base;

namespace DotNetModulith.Modules.Borrowing.Application.Jobs;

public sealed class OverdueDetectionJob
{
    /// <summary>
    /// TickerQ 函数名，同时作为 SeedCronTickers 的默认键
    /// </summary>
    public const string FunctionName = "Borrowing.OverdueDetection";

    /// <summary>
    /// 默认调度表达式（6 段含秒）：每 5 分钟整点触发
    /// </summary>
    public const string DefaultCronExpression = "0 */5 * * * *";

    private readonly BorrowingDbContext _dbContext;
    private readonly IBookService _bookService;
    private readonly IMemberService _memberService;
    private readonly ICapPublisher _capPublisher;
    private readonly ILogger<OverdueDetectionJob> _logger;
    private readonly OverdueDetectionOptions _options;

    public OverdueDetectionJob(
        BorrowingDbContext dbContext,
        IBookService bookService,
        IMemberService memberService,
        ICapPublisher capPublisher,
        IOptions<OverdueDetectionOptions> options,
        ILogger<OverdueDetectionJob> logger)
    {
        _dbContext = dbContext;
        _bookService = bookService;
        _memberService = memberService;
        _capPublisher = capPublisher;
        _logger = logger;
        _options = options.Value;
    }

    /// <summary>
    /// 检测超期借阅记录。
    /// 调度表达式由 JobHost 通过 SeedCronTickers 统一声明（每 5 分钟运行一次）。
    /// </summary>
    [TickerFunction(OverdueDetectionJob.FunctionName)]
    public async Task ExecuteAsync(TickerFunctionContext context, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.Date);

        var overdueRecords = await _dbContext.BorrowingRecords
            .AsTracking()
            .Where(x => x.Status == BorrowingStatus.Borrowed && x.DueDate < today)
            .OrderBy(x => x.DueDate)
            .Take(_options.BatchSize)
            .ToListAsync(cancellationToken);

        if (overdueRecords.Count == 0)
        {
            _logger.LogDebug("No overdue borrowing records found");
            return;
        }

        _logger.LogInformation("Found {Count} overdue borrowing records", overdueRecords.Count);

        var bookIds = overdueRecords.Select(x => x.BookId).Distinct();
        var memberIds = overdueRecords.Select(x => x.MemberId).Distinct();
        var bookTitles = await _bookService.GetBookTitlesByIdsAsync(bookIds, cancellationToken);
        var memberNames = await _memberService.GetMemberNamesByIdsAsync(memberIds, cancellationToken);

        foreach (var record in overdueRecords)
        {
            record.MarkOverdue(today, DateTimeOffset.UtcNow);

            var bookTitle = bookTitles.GetValueOrDefault(record.BookId, string.Empty);
            var memberName = memberNames.GetValueOrDefault(record.MemberId, string.Empty);
            var overdueDays = today.DayNumber - record.DueDate.DayNumber;

            await _capPublisher.PublishAsync(
                nameof(BookOverdueIntegrationEvent),
                new BookOverdueIntegrationEvent(
                    record.Id,
                    record.BookId,
                    bookTitle,
                    record.MemberId,
                    memberName,
                    record.DueDate,
                    overdueDays),
                cancellationToken: cancellationToken);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Overdue detection completed. Processed {Count} records", overdueRecords.Count);
    }
}
