namespace DotNetModulith.Abstractions.Results;

public static partial class ApiCodes
{
    /// <summary>
    /// 预约域业务码
    /// </summary>
    public static class Reservation
    {
        /// <summary>
        /// 预约记录不存在
        /// </summary>
        public const int NotFound = 60401;

        /// <summary>
        /// 当前状态不允许满足预约
        /// </summary>
        public const int InvalidStatusForFulfill = 60402;

        /// <summary>
        /// 当前状态不允许取消预约
        /// </summary>
        public const int InvalidStatusForCancel = 60403;

        /// <summary>
        /// 该会员对同一本图书已有待处理预约
        /// </summary>
        public const int DuplicatePendingReservation = 60404;

        /// <summary>
        /// 该图书没有待处理预约
        /// </summary>
        public const int NoPendingReservation = 60405;
    }
}
