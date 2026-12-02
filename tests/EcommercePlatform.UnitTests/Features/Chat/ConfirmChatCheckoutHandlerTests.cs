using EcommercePlatform.Application.Common.Interfaces;
using EcommercePlatform.Application.Features.Chat.Commands.ConfirmChatCheckout;
using EcommercePlatform.Application.Features.Orders.Commands.Checkout;
using EcommercePlatform.Application.Features.Orders.DTOs;
using EcommercePlatform.Domain.Enums;
using EcommercePlatform.Domain.Exceptions;
using MediatR;
using Moq;

namespace EcommercePlatform.UnitTests.Features.Chat;

public sealed class ConfirmChatCheckoutHandlerTests
{
    private readonly Mock<ICurrentUser> _currentUserMock = new();
    private readonly Mock<IChatSessionStore> _sessionStoreMock = new();
    private readonly Mock<ISender> _senderMock = new();

    [Fact]
    public async Task Handle_ShouldThrowNotFound_WhenTokenMissingOrExpired()
    {
        var userId = Guid.NewGuid();
        _currentUserMock.Setup(x => x.UserGuid).Returns(userId);
        _sessionStoreMock
            .Setup(x => x.GetPendingCheckoutAsync(userId, "expired-token", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PendingCheckoutState(
                "expired-token",
                userId,
                "Nguyen Van A",
                "0901234567",
                "District 1, HCMC",
                null,
                500_000m,
                "Summary",
                DateTimeOffset.UtcNow.AddMinutes(-1)));

        var handler = new ConfirmChatCheckoutHandler(
            _currentUserMock.Object,
            _sessionStoreMock.Object,
            _senderMock.Object);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            handler.Handle(new ConfirmChatCheckoutCommand("expired-token"), CancellationToken.None));

        _senderMock.Verify(
            s => s.Send(It.IsAny<CheckoutCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldRemoveToken_AndDispatchCheckoutCommand_WhenValid()
    {
        var userId = Guid.NewGuid();
        _currentUserMock.Setup(x => x.UserGuid).Returns(userId);

        var pending = new PendingCheckoutState(
            "valid-token",
            userId,
            "Nguyen Van A",
            "0901234567",
            "District 1, HCMC",
            "Call before delivery",
            500_000m,
            "Summary",
            DateTimeOffset.UtcNow.AddMinutes(5));

        _sessionStoreMock
            .Setup(x => x.GetPendingCheckoutAsync(userId, "valid-token", It.IsAny<CancellationToken>()))
            .ReturnsAsync(pending);

        var expectedOrder = new OrderDto(
            Guid.NewGuid(),
            userId,
            null,
            "ORD-2026-0001",
            OrderStatus.Pending.ToString(),
            500_000m,
            0m,
            0m,
            500_000m,
            "Nguyen Van A",
            "0901234567",
            "District 1, HCMC",
            "Call before delivery",
            DateTimeOffset.UtcNow,
            []);

        _senderMock
            .Setup(s => s.Send(
                It.Is<CheckoutCommand>(c =>
                    c.ShippingRecipientName == "Nguyen Van A" &&
                    c.ShippingPhone == "0901234567" &&
                    c.ShippingAddress == "District 1, HCMC"),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(expectedOrder);

        var handler = new ConfirmChatCheckoutHandler(
            _currentUserMock.Object,
            _sessionStoreMock.Object,
            _senderMock.Object);

        var result = await handler.Handle(new ConfirmChatCheckoutCommand("valid-token"), CancellationToken.None);

        Assert.Equal(expectedOrder.Id, result.Id);
        _sessionStoreMock.Verify(
            x => x.RemovePendingCheckoutAsync(userId, "valid-token", It.IsAny<CancellationToken>()),
            Times.Once);
    }
}
