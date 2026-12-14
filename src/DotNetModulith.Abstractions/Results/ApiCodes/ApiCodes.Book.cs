namespace DotNetModulith.Abstractions.Results;

public static partial class ApiCodes
{
    /// <summary>
    /// 图书域业务码
    /// </summary>
    public static class Book
    {
        /// <summary>
        /// 图书不存在
        /// </summary>
        public const int NotFound = 60101;

        /// <summary>
        /// 分类不存在
        /// </summary>
        public const int CategoryNotFound = 60102;

        /// <summary>
        /// ISBN 已存在
        /// </summary>
        public const int IsbnAlreadyExists = 60103;

        /// <summary>
        /// 没有可借阅的复本
        /// </summary>
        public const int NoAvailableCopies = 60104;

        /// <summary>
        /// 所有复本均已归还
        /// </summary>
        public const int AllCopiesReturned = 60105;
    }
}
