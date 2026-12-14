using DotNetModulith.Abstractions.Events;
using FluentAssertions;
using Xunit;

namespace DotNetModulith.UnitTests;

public class IntegrationEventTests
{
    [Fact]
    public void IntegrationEvent_ShouldAssignIdentityAndTypeOnConstruction()
    {
        var before = DateTimeOffset.UtcNow;

        var @event = new BookBorrowedIntegrationEvent(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "深入理解计算机系统",
            Guid.NewGuid(),
            "测试会员",
            new DateOnly(2026, 7, 1));

        @event.EventId.Should().NotBeEmpty();
        @event.EventType.Should().Be(nameof(BookBorrowedIntegrationEvent));
        @event.OccurredAt.Should().BeOnOrAfter(before);
    }

    [Fact]
    public void IntegrationEvent_ShouldAssignDistinctEventIds()
    {
        var first = new BookReturnedIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), "图书", Guid.NewGuid(), "会员", new DateOnly(2026, 7, 1));
        var second = new BookReturnedIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), "图书", Guid.NewGuid(), "会员", new DateOnly(2026, 7, 1));

        first.EventId.Should().NotBe(second.EventId);
    }

    [Fact]
    public void ReservationCreatedEvent_ShouldCarryQueuePosition()
    {
        var reservationId = Guid.NewGuid();

        var @event = new ReservationCreatedIntegrationEvent(
            reservationId,
            Guid.NewGuid(),
            "三体",
            Guid.NewGuid(),
            "测试会员",
            new DateOnly(2026, 7, 1),
            3);

        @event.ReservationId.Should().Be(reservationId);
        @event.QueuePosition.Should().Be(3);
        @event.EventType.Should().Be(nameof(ReservationCreatedIntegrationEvent));
    }

    [Fact]
    public void ReservationAvailableEvent_ShouldBeDistinctTypeFromCreated()
    {
        typeof(ReservationAvailableIntegrationEvent)
            .Should().NotBe(typeof(ReservationCreatedIntegrationEvent));

        var created = new ReservationCreatedIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), "三体", Guid.NewGuid(), "会员", new DateOnly(2026, 7, 1), 1);
        var available = new ReservationAvailableIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), "三体", Guid.NewGuid(), "会员", new DateOnly(2026, 7, 1));

        created.EventType.Should().NotBe(available.EventType);
    }
}
