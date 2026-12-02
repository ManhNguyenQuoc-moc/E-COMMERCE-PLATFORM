using System.Text.Json;
using EcommercePlatform.Application.Common.Interfaces;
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

        // Realtime SSE monitor stream for observing Swagger / Frontend chatbot execution steps live (Dev only)
        app.MapGet("/api/v1/chat/monitor/stream", async (
                HttpContext httpContext,
                IChatTraceBroadcaster broadcaster,
                IHostEnvironment environment,
                CancellationToken cancellationToken) =>
            {
                if (!environment.IsDevelopment())
                {
                    httpContext.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }

                httpContext.Response.Headers.ContentType = "text/event-stream; charset=utf-8";
                httpContext.Response.Headers.CacheControl = "no-cache";
                httpContext.Response.Headers.Connection = "keep-alive";
                httpContext.Response.Headers["X-Accel-Buffering"] = "no";

                var jsonOpts = new JsonSerializerOptions(JsonSerializerDefaults.Web);

                foreach (var past in broadcaster.GetRecentEvents())
                {
                    await httpContext.Response.WriteAsync(
                        $"data: {JsonSerializer.Serialize(past, jsonOpts)}\n\n",
                        cancellationToken);
                }
                await httpContext.Response.Body.FlushAsync(cancellationToken);

                await foreach (var evt in broadcaster.SubscribeAsync(cancellationToken))
                {
                    await httpContext.Response.WriteAsync(
                        $"data: {JsonSerializer.Serialize(evt, jsonOpts)}\n\n",
                        cancellationToken);
                    await httpContext.Response.Body.FlushAsync(cancellationToken);
                }
            })
            .WithTags("Chat")
            .WithName("StreamChatMonitor")
            .AllowAnonymous();

        return app;
    }
}
