namespace DotNetModulith.Abstractions.Results;

public static partial class ApiCodes
{
    /// <summary>
    /// 借阅域业务码
    /// </summary>
    public static class Borrowing
    {
        /// <summary>
        /// 借阅记录不存在
        /// </summary>
        public const int NotFound = 60301;

        /// <summary>
        /// 当前状态不允许归还
        /// </summary>
        public const int InvalidStatusForReturn = 60302;

        /// <summary>
        /// 当前状态不允许续借
        /// </summary>
        public const int InvalidStatusForRenew = 60303;

        /// <summary>
        /// 已达到最大续借次数
        /// </summary>
        public const int MaxRenewalReached = 60304;

        /// <summary>
        /// 当前状态不允许标记遗失
        /// </summary>
        public const int InvalidStatusForMarkLost = 60305;

        /// <summary>
        /// 该会员已借阅同一本图书且尚未归还
        /// </summary>
        public const int AlreadyBorrowedSameBook = 60306;
    }
}
