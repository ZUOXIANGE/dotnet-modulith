using DotNetCore.CAP;
using DotNetModulith.Abstractions.Events;
using DotNetModulith.Modules.Books.Application;
using DotNetModulith.Modules.Members.Application;
using DotNetModulith.Modules.Reservation.Domain;
using DotNetModulith.Modules.Reservation.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TickerQ.Utilities.Base;

namespace DotNetModulith.Modules.Reservation.Application.Jobs;

public sealed class ReservationExpiryJob
{
    /// <summary>
    /// TickerQ 函数名，同时作为 SeedCronTickers 的默认键
    /// </summary>
    public const string FunctionName = "Reservation.ExpiryScan";

    /// <summary>
    /// 默认调度表达式（6 段含秒）：每 10 分钟整点触发
    /// </summary>
    public const string DefaultCronExpression = "0 */10 * * * *";

    private readonly ReservationDbContext _dbContext;
    private readonly IBookService _bookService;
    private readonly IMemberService _memberService;
    private readonly ICapPublisher _capPublisher;
    private readonly ILogger<ReservationExpiryJob> _logger;
    private readonly ReservationExpiryOptions _options;

    public ReservationExpiryJob(
        ReservationDbContext dbContext,
        IBookService bookService,
        IMemberService memberService,
        ICapPublisher capPublisher,
        IOptions<ReservationExpiryOptions> options,
        ILogger<ReservationExpiryJob> logger)
    {
        _dbContext = dbContext;
        _bookService = bookService;
        _memberService = memberService;
        _capPublisher = capPublisher;
        _logger = logger;
        _options = options.Value;
    }

    /// <summary>
    /// 扫描并标记过期预约。
    /// 调度表达式由 JobHost 通过 SeedCronTickers 统一声明（每 10 分钟运行一次）。
    /// </summary>
    [TickerFunction(FunctionName)]
    public async Task ExecuteAsync(TickerFunctionContext context, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.Date);

        var expiredReservations = await _dbContext.Reservations
            .AsTracking()
            .Where(x => x.Status == ReservationStatus.Pending && x.ExpiryDate < today)
            .OrderBy(x => x.ExpiryDate)
            .Take(_options.BatchSize)
            .ToListAsync(cancellationToken);

        if (expiredReservations.Count == 0)
        {
            _logger.LogDebug("No expired reservations found");
            return;
        }

        _logger.LogInformation("Found {Count} expired reservations", expiredReservations.Count);

        var bookIds = expiredReservations.Select(x => x.BookId).Distinct();
        var memberIds = expiredReservations.Select(x => x.MemberId).Distinct();
        var bookTitles = await _bookService.GetBookTitlesByIdsAsync(bookIds, cancellationToken);
        var memberNames = await _memberService.GetMemberNamesByIdsAsync(memberIds, cancellationToken);

        foreach (var reservation in expiredReservations)
        {
            reservation.MarkExpired(today, DateTimeOffset.UtcNow);

            var bookTitle = bookTitles.GetValueOrDefault(reservation.BookId, string.Empty);
            var memberName = memberNames.GetValueOrDefault(reservation.MemberId, string.Empty);

            await _capPublisher.PublishAsync(
                nameof(ReservationExpiredIntegrationEvent),
                new ReservationExpiredIntegrationEvent(
                    reservation.Id,
                    reservation.BookId,
                    bookTitle,
                    reservation.MemberId,
                    memberName,
                    reservation.ExpiryDate),
                cancellationToken: cancellationToken);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Reservation expiry scan completed. Processed {Count} records", expiredReservations.Count);
    }
}
