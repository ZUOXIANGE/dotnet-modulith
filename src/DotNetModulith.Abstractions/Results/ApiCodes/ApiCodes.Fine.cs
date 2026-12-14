namespace DotNetModulith.Abstractions.Results;

public static partial class ApiCodes
{
    /// <summary>
    /// 罚款域业务码
    /// </summary>
    public static class Fine
    {
        /// <summary>
        /// 罚款记录不存在
        /// </summary>
        public const int NotFound = 60501;

        /// <summary>
        /// 当前状态不允许支付
        /// </summary>
        public const int InvalidStatusForPay = 60502;

        /// <summary>
        /// 当前状态不允许减免
        /// </summary>
        public const int InvalidStatusForWaive = 60503;

        /// <summary>
        /// 罚款金额必须大于零
        /// </summary>
        public const int InvalidAmount = 60504;

        /// <summary>
        /// 罚款原因不合法
        /// </summary>
        public const int InvalidReason = 60505;
    }
}
