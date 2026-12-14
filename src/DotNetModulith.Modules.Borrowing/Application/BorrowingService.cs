using DotNetCore.CAP;
using DotNetModulith.Abstractions.Events;
using DotNetModulith.Abstractions.Exceptions;
using DotNetModulith.Abstractions.Results;
using DotNetModulith.Modules.Books.Application;
using DotNetModulith.Modules.Borrowing.Domain;
using DotNetModulith.Modules.Borrowing.Infrastructure;
using DotNetModulith.Modules.Members.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DotNetModulith.Modules.Borrowing.Application;

internal sealed class BorrowingService : IBorrowingService
{
    private readonly BorrowingDbContext _dbContext;
    private readonly IBookService _bookService;
    private readonly IMemberService _memberService;
    private readonly ICapPublisher _capPublisher;
    private readonly BorrowingOptions _options;

    public BorrowingService(
        BorrowingDbContext dbContext,
        IBookService bookService,
        IMemberService memberService,
        ICapPublisher capPublisher,
        IOptions<BorrowingOptions> options)
    {
        _dbContext = dbContext;
        _bookService = bookService;
        _memberService = memberService;
        _capPublisher = capPublisher;
        _options = options.Value;
    }

    public async Task<BorrowingListItem[]> GetBorrowingsAsync(string? keyword, string? status, int page, int pageSize, CancellationToken ct)
    {
        var query = await BuildQueryAsync(keyword, status, ct);

        var items = await query
            .OrderByDescending(x => x.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new BorrowingListItem(
                x.Id,
                x.BookId,
                string.Empty,
                x.MemberId,
                string.Empty,
                x.BorrowDate,
                x.DueDate,
                x.ReturnDate,
                x.Status.ToString(),
                x.RenewalCount,
                x.CreatedAt))
            .ToArrayAsync(ct);

        if (items.Length > 0)
        {
            var bookIds = items.Select(x => x.BookId).Distinct();
            var memberIds = items.Select(x => x.MemberId).Distinct();
            var bookTitles = await _bookService.GetBookTitlesByIdsAsync(bookIds, ct);
            var memberNames = await _memberService.GetMemberNamesByIdsAsync(memberIds, ct);
            for (var i = 0; i < items.Length; i++)
            {
                items[i] = items[i] with
                {
                    BookTitle = bookTitles.GetValueOrDefault(items[i].BookId, string.Empty),
                    MemberName = memberNames.GetValueOrDefault(items[i].MemberId, string.Empty)
                };
            }
        }

        return items;
    }

    public async Task<int> GetBorrowingsCountAsync(string? keyword, string? status, CancellationToken ct)
    {
        var query = await BuildQueryAsync(keyword, status, ct);
        return await query.CountAsync(ct);
    }

    /// <summary>
    /// 组合状态过滤与关键字过滤。关键字跨模块匹配图书（书名/ISBN/作者）与会员（姓名/手机号/邮箱），
    /// 因此先在各自模块解析出 ID 集合，再在借阅表内做 IN 过滤。
    /// </summary>
    private async Task<IQueryable<BorrowingRecordEntity>> BuildQueryAsync(string? keyword, string? status, CancellationToken ct)
    {
        var query = _dbContext.BorrowingRecords.AsQueryable();

        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<BorrowingStatus>(status, true, out var borrowingStatus))
            query = query.Where(x => x.Status == borrowingStatus);

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = keyword.Trim();
            Guid[] bookIds = [.. await _bookService.GetBookIdsByKeywordAsync(kw, ct)];
            Guid[] memberIds = [.. await _memberService.GetMemberIdsByKeywordAsync(kw, ct)];

            query = query.Where(x => bookIds.Contains(x.BookId) || memberIds.Contains(x.MemberId));
        }

        return query;
    }

    public async Task<BorrowingDetails?> GetBorrowingByIdAsync(Guid id, CancellationToken ct)
    {
        var borrowing = await _dbContext.BorrowingRecords
            .Where(x => x.Id == id)
            .Select(x => new BorrowingDetails(
                x.Id,
                x.BookId,
                string.Empty,
                x.MemberId,
                string.Empty,
                x.BorrowDate,
                x.DueDate,
                x.ReturnDate,
                x.Status.ToString(),
                x.RenewalCount,
                x.Notes,
                x.CreatedAt,
                x.UpdatedAt))
            .FirstOrDefaultAsync(ct);

        if (borrowing is not null)
        {
            var bookTitles = await _bookService.GetBookTitlesByIdsAsync(new[] { borrowing.BookId }, ct);
            var memberNames = await _memberService.GetMemberNamesByIdsAsync(new[] { borrowing.MemberId }, ct);
            borrowing = borrowing with
            {
                BookTitle = bookTitles.GetValueOrDefault(borrowing.BookId, string.Empty),
                MemberName = memberNames.GetValueOrDefault(borrowing.MemberId, string.Empty)
            };
        }

        return borrowing;
    }

    public async Task<BorrowingDetails> BorrowBookAsync(CreateBorrowingInput input, CancellationToken ct)
    {
        var book = await _bookService.GetBookByIdAsync(input.BookId, ct);
        if (book is null)
            throw new BusinessException("book not found", ApiCodes.Book.NotFound);

        var member = await _memberService.GetMemberByIdAsync(input.MemberId, ct);
        if (member is null)
            throw new BusinessException("member not found", ApiCodes.Member.NotFound);

        if (member.Status != "Active")
            throw new BusinessException("member is not active", ApiCodes.Member.NotActive);

        if (member.CurrentBorrowCount >= member.MaxBorrowCount)
            throw new BusinessException("member has reached maximum borrow limit", ApiCodes.Member.BorrowLimitReached);

        var activeBorrowings = await _dbContext.BorrowingRecords
            .CountAsync(x => x.MemberId == input.MemberId && x.BookId == input.BookId
                && (x.Status == BorrowingStatus.Borrowed || x.Status == BorrowingStatus.Overdue), ct);
        if (activeBorrowings > 0)
            throw new BusinessException("member has already borrowed this book", ApiCodes.Borrowing.AlreadyBorrowedSameBook);

        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.Date);
        var dueDate = today.AddDays(input.BorrowDays);

        var entity = BorrowingRecordEntity.Create(input.BookId, input.MemberId, today, dueDate, now);

        using var transaction = _dbContext.Database.BeginTransaction(_capPublisher, autoCommit: false);

        await _bookService.BorrowBookAsync(input.BookId, ct);
        await _memberService.IncrementBorrowCountAsync(input.MemberId, ct);

        _dbContext.BorrowingRecords.Add(entity);
        await _dbContext.SaveChangesAsync(ct);

        await _capPublisher.PublishAsync(
            nameof(BookBorrowedIntegrationEvent),
            new BookBorrowedIntegrationEvent(
                entity.Id,
                entity.BookId,
                book.Title,
                entity.MemberId,
                member.Name,
                entity.DueDate),
            cancellationToken: ct);

        transaction.Commit();

        return new BorrowingDetails(
            entity.Id,
            entity.BookId,
            book.Title,
            entity.MemberId,
            member.Name,
            entity.BorrowDate,
            entity.DueDate,
            entity.ReturnDate,
            entity.Status.ToString(),
            entity.RenewalCount,
            entity.Notes,
            entity.CreatedAt,
            entity.UpdatedAt);
    }

    public async Task<BorrowingDetails> ReturnBookAsync(Guid borrowingId, ReturnBorrowingInput input, CancellationToken ct)
    {
        var entity = await _dbContext.BorrowingRecords.AsTracking().FirstOrDefaultAsync(x => x.Id == borrowingId, ct);
        if (entity is null)
            throw new BusinessException("borrowing record not found", ApiCodes.Borrowing.NotFound);

        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.Date);

        entity.Return(today, now);

        if (!string.IsNullOrWhiteSpace(input.Notes))
            entity.Notes = input.Notes;

        using var transaction = _dbContext.Database.BeginTransaction(_capPublisher, autoCommit: false);

        await _bookService.ReturnBookAsync(entity.BookId, ct);
        await _memberService.DecrementBorrowCountAsync(entity.MemberId, ct);
        await _dbContext.SaveChangesAsync(ct);

        var book = await _bookService.GetBookByIdAsync(entity.BookId, ct);
        var member = await _memberService.GetMemberByIdAsync(entity.MemberId, ct);

        await _capPublisher.PublishAsync(
            nameof(BookReturnedIntegrationEvent),
            new BookReturnedIntegrationEvent(
                entity.Id,
                entity.BookId,
                book?.Title ?? string.Empty,
                entity.MemberId,
                member?.Name ?? string.Empty,
                today),
            cancellationToken: ct);

        transaction.Commit();

        return new BorrowingDetails(
            entity.Id,
            entity.BookId,
            book?.Title ?? string.Empty,
            entity.MemberId,
            member?.Name ?? string.Empty,
            entity.BorrowDate,
            entity.DueDate,
            entity.ReturnDate,
            entity.Status.ToString(),
            entity.RenewalCount,
            entity.Notes,
            entity.CreatedAt,
            entity.UpdatedAt);
    }

    public async Task<BorrowingDetails> RenewBorrowingAsync(Guid borrowingId, CancellationToken ct)
    {
        var entity = await _dbContext.BorrowingRecords.AsTracking().FirstOrDefaultAsync(x => x.Id == borrowingId, ct);
        if (entity is null)
            throw new BusinessException("borrowing record not found", ApiCodes.Borrowing.NotFound);

        var now = DateTimeOffset.UtcNow;
        var newDueDate = entity.DueDate.AddDays(_options.RenewalDays);

        entity.Renew(newDueDate, _options.MaxRenewalCount, now);
        await _dbContext.SaveChangesAsync(ct);

        var book = await _bookService.GetBookByIdAsync(entity.BookId, ct);
        var member = await _memberService.GetMemberByIdAsync(entity.MemberId, ct);

        return new BorrowingDetails(
            entity.Id,
            entity.BookId,
            book?.Title ?? string.Empty,
            entity.MemberId,
            member?.Name ?? string.Empty,
            entity.BorrowDate,
            entity.DueDate,
            entity.ReturnDate,
            entity.Status.ToString(),
            entity.RenewalCount,
            entity.Notes,
            entity.CreatedAt,
            entity.UpdatedAt);
    }

    public async Task<BorrowingDetails> MarkLostAsync(Guid borrowingId, CancellationToken ct)
    {
        var entity = await _dbContext.BorrowingRecords.AsTracking().FirstOrDefaultAsync(x => x.Id == borrowingId, ct);
        if (entity is null)
            throw new BusinessException("borrowing record not found", ApiCodes.Borrowing.NotFound);

        entity.MarkLost(DateTimeOffset.UtcNow);
        await _dbContext.SaveChangesAsync(ct);

        var book = await _bookService.GetBookByIdAsync(entity.BookId, ct);
        var member = await _memberService.GetMemberByIdAsync(entity.MemberId, ct);

        return new BorrowingDetails(
            entity.Id,
            entity.BookId,
            book?.Title ?? string.Empty,
            entity.MemberId,
            member?.Name ?? string.Empty,
            entity.BorrowDate,
            entity.DueDate,
            entity.ReturnDate,
            entity.Status.ToString(),
            entity.RenewalCount,
            entity.Notes,
            entity.CreatedAt,
            entity.UpdatedAt);
    }
}
