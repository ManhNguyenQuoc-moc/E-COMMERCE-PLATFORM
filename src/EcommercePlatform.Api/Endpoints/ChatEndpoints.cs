using EcommercePlatform.Application.Features.Chat.Commands.ClearChatSession;
using EcommercePlatform.Application.Features.Chat.Commands.ConfirmChatCheckout;
using EcommercePlatform.Application.Features.Chat.Commands.SendChatMessage;
using EcommercePlatform.Application.Features.Chat.DTOs;
using EcommercePlatform.Application.Features.Orders.DTOs;
using MediatR;

namespace EcommercePlatform.Api.Endpoints;

public static class ChatEndpoints
{
    public static IEndpointRouteBuilder MapChatEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/chat")
            .WithTags("Chat")
            .RequireAuthorization("UserOrAdmin");

        group.MapPost("/messages", async (
                SendChatMessageCommand command,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var response = await sender.Send(command, cancellationToken);
                return TypedResults.Ok(response);
            })
            .WithName("SendChatMessage")
            .RequireRateLimiting("ChatRatePolicy")
            .Produces<ChatResponseDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapPost("/confirm-checkout", async (
                ConfirmChatCheckoutCommand command,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var order = await sender.Send(command, cancellationToken);
                return TypedResults.Created($"/api/v1/orders/{order.Id}", order);
            })
            .WithName("ConfirmChatCheckout")
            .RequireRateLimiting("CartWritePolicy")
            .Produces<OrderDto>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapDelete("/sessions/{sessionId}", async (
                string sessionId,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                await sender.Send(new ClearChatSessionCommand(sessionId), cancellationToken);
                return TypedResults.NoContent();
            })
            .WithName("ClearChatSession")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        return app;
    }
}
