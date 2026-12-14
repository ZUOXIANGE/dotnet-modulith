namespace DotNetModulith.Abstractions.Results;

public static partial class ApiCodes
{
    /// <summary>
    /// 会员域业务码
    /// </summary>
    public static class Member
    {
        /// <summary>
        /// 会员不存在
        /// </summary>
        public const int NotFound = 60201;

        /// <summary>
        /// 手机号已存在
        /// </summary>
        public const int PhoneAlreadyExists = 60202;

        /// <summary>
        /// 会员类型不合法
        /// </summary>
        public const int InvalidMembershipType = 60203;

        /// <summary>
        /// 会员状态不是激活态
        /// </summary>
        public const int NotActive = 60204;

        /// <summary>
        /// 已达到最大借阅数量
        /// </summary>
        public const int BorrowLimitReached = 60205;

        /// <summary>
        /// 当前没有在借图书
        /// </summary>
        public const int NoBorrowedBooks = 60206;

        /// <summary>
        /// 已注销会员不能停用
        /// </summary>
        public const int CannotSuspendCancelled = 60207;

        /// <summary>
        /// 仍有在借图书，不能注销
        /// </summary>
        public const int CannotCancelWithBorrowedBooks = 60208;
    }
}
