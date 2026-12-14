using System.Text.Json.Serialization;

namespace DotNetModulith.Abstractions.Events;

/// <summary>
/// 预约创建事件。表示会员成功进入某本图书的预约队列，
/// 与「图书可取」语义不同，后者由 <see cref="ReservationAvailableIntegrationEvent"/> 表达。
/// </summary>
public sealed record ReservationCreatedIntegrationEvent : IntegrationEvent
{
    public Guid ReservationId { get; init; }
    public Guid BookId { get; init; }
    public string BookTitle { get; init; } = string.Empty;
    public Guid MemberId { get; init; }
    public string MemberName { get; init; } = string.Empty;
    public DateOnly ExpiryDate { get; init; }
    public int QueuePosition { get; init; }

    [JsonConstructor]
    public ReservationCreatedIntegrationEvent(
        Guid reservationId,
        Guid bookId,
        string bookTitle,
        Guid memberId,
        string memberName,
        DateOnly expiryDate,
        int queuePosition)
    {
        ReservationId = reservationId;
        BookId = bookId;
        BookTitle = bookTitle;
        MemberId = memberId;
        MemberName = memberName;
        ExpiryDate = expiryDate;
        QueuePosition = queuePosition;
    }
}
