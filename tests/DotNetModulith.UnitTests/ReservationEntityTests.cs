using DotNetModulith.Abstractions.Exceptions;
using DotNetModulith.Abstractions.Results;
using DotNetModulith.Modules.Reservation.Domain;
using FluentAssertions;
using Xunit;

namespace DotNetModulith.UnitTests;

public class ReservationEntityTests
{
    private static ReservationEntity CreatePending(DateOnly? expiryDate = null)
        => ReservationEntity.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            new DateOnly(2026, 6, 1),
            expiryDate ?? new DateOnly(2026, 6, 8),
            1,
            DateTimeOffset.UtcNow);

    [Fact]
    public void Create_ShouldInitializePropertiesCorrectly()
    {
        var now = DateTimeOffset.UtcNow;
        var bookId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var reserveDate = new DateOnly(2026, 6, 1);
        var expiryDate = new DateOnly(2026, 6, 8);

        var entity = ReservationEntity.Create(bookId, memberId, reserveDate, expiryDate, 3, now);

        entity.Id.Should().NotBeEmpty();
        entity.BookId.Should().Be(bookId);
        entity.MemberId.Should().Be(memberId);
        entity.ReserveDate.Should().Be(reserveDate);
        entity.ExpiryDate.Should().Be(expiryDate);
        entity.Status.Should().Be(ReservationStatus.Pending);
        entity.QueuePosition.Should().Be(3);
        entity.CreatedAt.Should().Be(now);
        entity.UpdatedAt.Should().Be(now);
    }

    [Fact]
    public void Fulfill_WhenPending_ShouldSetStatusToFulfilled()
    {
        var entity = CreatePending();
        var now = DateTimeOffset.UtcNow;

        entity.Fulfill(now);

        entity.Status.Should().Be(ReservationStatus.Fulfilled);
        entity.UpdatedAt.Should().Be(now);
    }

    [Fact]
    public void Fulfill_WhenNotPending_ShouldThrowBusinessException()
    {
        var entity = CreatePending();
        entity.Cancel(DateTimeOffset.UtcNow);

        var act = () => entity.Fulfill(DateTimeOffset.UtcNow);

        act.Should().Throw<BusinessException>()
            .Where(e => e.Code == ApiCodes.Reservation.InvalidStatusForFulfill);
    }

    [Fact]
    public void Cancel_WhenPending_ShouldSetStatusToCancelled()
    {
        var entity = CreatePending();
        var now = DateTimeOffset.UtcNow;

        entity.Cancel(now);

        entity.Status.Should().Be(ReservationStatus.Cancelled);
        entity.UpdatedAt.Should().Be(now);
    }

    [Fact]
    public void Cancel_WhenFulfilled_ShouldThrowBusinessException()
    {
        var entity = CreatePending();
        entity.Fulfill(DateTimeOffset.UtcNow);

        var act = () => entity.Cancel(DateTimeOffset.UtcNow);

        act.Should().Throw<BusinessException>()
            .Where(e => e.Code == ApiCodes.Reservation.InvalidStatusForCancel);
    }

    [Fact]
    public void MarkExpired_WhenPastExpiryDate_ShouldSetStatusToExpired()
    {
        var entity = CreatePending(new DateOnly(2026, 6, 8));
        var now = DateTimeOffset.UtcNow;

        entity.MarkExpired(new DateOnly(2026, 6, 9), now);

        entity.Status.Should().Be(ReservationStatus.Expired);
        entity.UpdatedAt.Should().Be(now);
    }

    [Fact]
    public void MarkExpired_OnExpiryDate_ShouldNotChangeStatus()
    {
        var entity = CreatePending(new DateOnly(2026, 6, 8));

        entity.MarkExpired(new DateOnly(2026, 6, 8), DateTimeOffset.UtcNow);

        entity.Status.Should().Be(ReservationStatus.Pending);
    }

    [Fact]
    public void MarkExpired_WhenAlreadyCancelled_ShouldNotChangeStatus()
    {
        var entity = CreatePending(new DateOnly(2026, 6, 8));
        entity.Cancel(DateTimeOffset.UtcNow);

        entity.MarkExpired(new DateOnly(2026, 6, 30), DateTimeOffset.UtcNow);

        entity.Status.Should().Be(ReservationStatus.Cancelled);
    }
}
