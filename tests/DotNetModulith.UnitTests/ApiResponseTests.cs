using DotNetModulith.Abstractions.Exceptions;
using DotNetModulith.Abstractions.Results;
using FluentAssertions;
using Xunit;

namespace DotNetModulith.UnitTests;

public class ApiResponseTests
{
    [Fact]
    public void Success_ShouldUseSuccessCodeByDefault()
    {
        var response = ApiResponse.Success(new { Value = 1 });

        response.Code.Should().Be(ApiCodes.Common.Success);
        response.Msg.Should().Be("success");
        response.Data.Should().NotBeNull();
    }

    [Fact]
    public void Success_WithoutData_ShouldReturnNullData()
    {
        var response = ApiResponse.Success();

        response.Code.Should().Be(ApiCodes.Common.Success);
        response.Data.Should().BeNull();
    }

    [Fact]
    public void Failure_ShouldCarryBusinessCodeAndMessage()
    {
        var response = ApiResponse.Failure("book not found", ApiCodes.Book.NotFound);

        response.Code.Should().Be(ApiCodes.Book.NotFound);
        response.Msg.Should().Be("book not found");
        response.Data.Should().BeNull();
    }

    [Fact]
    public void ApiResponse_ShouldExposeNonGenericContract()
    {
        IApiResponse response = ApiResponse.Failure("book not found", ApiCodes.Book.NotFound);

        response.Code.Should().Be(ApiCodes.Book.NotFound);
        response.Msg.Should().Be("book not found");
    }

    [Theory]
    [InlineData("ar-SA")]
    [InlineData("th-TH")]
    [InlineData("fa-IR")]
    public void FormatBizCode_ShouldUseInvariantCulture(string cultureName)
    {
        // 响应头必须是 ASCII 数字，否则网关与日志系统解析会失败
        var original = System.Globalization.CultureInfo.CurrentCulture;

        try
        {
            System.Globalization.CultureInfo.CurrentCulture =
                System.Globalization.CultureInfo.GetCultureInfo(cultureName);

            ApiHeaderNames.FormatBizCode(ApiCodes.Fine.InvalidStatusForPay).Should().Be("60502");
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void BusinessException_ShouldDefaultToValidationFailedCode()
    {
        var exception = new BusinessException("invalid input");

        exception.Code.Should().Be(ApiCodes.Common.ValidationFailed);
        exception.Payload.Should().BeNull();
    }

    [Fact]
    public void BusinessException_ShouldCarryCodeAndPayload()
    {
        var payload = new { Field = "isbn" };

        var exception = new BusinessException("isbn already exists", ApiCodes.Book.IsbnAlreadyExists, payload);

        exception.Code.Should().Be(ApiCodes.Book.IsbnAlreadyExists);
        exception.Payload.Should().Be(payload);
    }

    [Fact]
    public void ApiCodes_ShouldNotCollideAcrossDomains()
    {
        var codes = new[]
        {
            ApiCodes.Common.Success,
            ApiCodes.Common.ValidationFailed,
            ApiCodes.Common.Unauthorized,
            ApiCodes.Common.Forbidden,
            ApiCodes.Common.NotFound,
            ApiCodes.Common.InternalError,
            ApiCodes.Auth.InvalidCredentials,
            ApiCodes.Auth.InvalidToken,
            ApiCodes.Auth.UserDisabled,
            ApiCodes.Auth.CaptchaInvalid,
            ApiCodes.User.UserNameAlreadyExists,
            ApiCodes.User.EmailAlreadyExists,
            ApiCodes.User.RoleNotFound,
            ApiCodes.User.InvalidPermission,
            ApiCodes.User.RoleNameAlreadyExists,
            ApiCodes.User.InvalidCurrentPassword,
            ApiCodes.Book.NotFound,
            ApiCodes.Book.CategoryNotFound,
            ApiCodes.Book.IsbnAlreadyExists,
            ApiCodes.Book.NoAvailableCopies,
            ApiCodes.Book.AllCopiesReturned,
            ApiCodes.Member.NotFound,
            ApiCodes.Member.PhoneAlreadyExists,
            ApiCodes.Member.InvalidMembershipType,
            ApiCodes.Member.NotActive,
            ApiCodes.Member.BorrowLimitReached,
            ApiCodes.Member.NoBorrowedBooks,
            ApiCodes.Member.CannotSuspendCancelled,
            ApiCodes.Member.CannotCancelWithBorrowedBooks,
            ApiCodes.Borrowing.NotFound,
            ApiCodes.Borrowing.InvalidStatusForReturn,
            ApiCodes.Borrowing.InvalidStatusForRenew,
            ApiCodes.Borrowing.MaxRenewalReached,
            ApiCodes.Borrowing.InvalidStatusForMarkLost,
            ApiCodes.Borrowing.AlreadyBorrowedSameBook,
            ApiCodes.Reservation.NotFound,
            ApiCodes.Reservation.InvalidStatusForFulfill,
            ApiCodes.Reservation.InvalidStatusForCancel,
            ApiCodes.Reservation.DuplicatePendingReservation,
            ApiCodes.Reservation.NoPendingReservation,
            ApiCodes.Fine.NotFound,
            ApiCodes.Fine.InvalidStatusForPay,
            ApiCodes.Fine.InvalidStatusForWaive,
            ApiCodes.Fine.InvalidAmount,
            ApiCodes.Fine.InvalidReason
        };

        codes.Should().OnlyHaveUniqueItems();
    }
}
