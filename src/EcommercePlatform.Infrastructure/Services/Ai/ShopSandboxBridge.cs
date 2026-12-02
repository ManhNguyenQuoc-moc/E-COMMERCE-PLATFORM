using EcommercePlatform.Application.Common.Interfaces;
using EcommercePlatform.Application.Features.Cart.Commands.AddToCart;
using EcommercePlatform.Application.Features.Cart.Commands.ApplyCoupon;
using EcommercePlatform.Application.Features.Cart.Commands.UpdateCartItem;
using EcommercePlatform.Application.Features.Cart.Queries.GetCart;
using EcommercePlatform.Application.Features.Products.Queries.GetProducts;
using EcommercePlatform.Application.Features.Reviews.Queries.GetProductReviews;
using MediatR;

namespace EcommercePlatform.Infrastructure.Services.Ai;

/// <summary>
/// Safe bridge exposed as global `shop` object inside the Jint JS Sandbox.
/// All calls execute via MediatR under the authenticated JWT ICurrentUser context.
/// </summary>
public sealed class ShopSandboxBridge(
    ISender sender,
    ICurrentUser currentUser,
    IChatSessionStore sessionStore,
    CancellationToken cancellationToken)
{
    public object[] searchProducts(IDictionary<string, object>? options = null)
    {
        var search = GetString(options, "search");
        var minPrice = GetDecimal(options, "minPrice");
        var maxPrice = GetDecimal(options, "maxPrice");
        var page = Math.Max(1, GetInt(options, "page") ?? 1);
        var size = Math.Clamp(GetInt(options, "size") ?? 20, 1, 50);

        var result = sender.Send(
            new GetProductsQuery(page, size, null, search, minPrice, maxPrice),
            cancellationToken).GetAwaiter().GetResult();

        return result.Items.Select(p => (object)new Dictionary<string, object>
        {
            ["id"] = p.Id.ToString(),
            ["name"] = p.Name,
            ["sku"] = p.Sku,
            ["price"] = Convert.ToDouble(p.Price),
            ["stockQuantity"] = p.StockQuantity,
            ["categoryName"] = p.CategoryName ?? string.Empty
        }).ToArray();
    }

    public IDictionary<string, object> getProductRating(string productId)
    {
        if (!Guid.TryParse(productId, out var id))
        {
            throw new ArgumentException($"Invalid productId GUID: '{productId}'.");
        }

        var summary = sender.Send(
            new GetProductReviewsQuery(id, Page: 1, Size: 1),
            cancellationToken).GetAwaiter().GetResult();

        return new Dictionary<string, object>
        {
            ["productId"] = id.ToString(),
            ["averageRating"] = Convert.ToDouble(summary.AverageRating),
            ["totalReviews"] = summary.TotalReviews
        };
    }

    public IDictionary<string, object> getCart()
    {
        var cart = sender.Send(new GetCartQuery(), cancellationToken).GetAwaiter().GetResult();
        return new Dictionary<string, object>
        {
            ["items"] = cart.Items.Select(i => (object)new Dictionary<string, object>
            {
                ["cartItemId"] = i.Id.ToString(),
                ["productId"] = i.ProductId.ToString(),
                ["productName"] = i.ProductName,
                ["unitPrice"] = Convert.ToDouble(i.UnitPrice),
                ["quantity"] = i.Quantity,
                ["lineTotal"] = Convert.ToDouble(i.LineTotal)
            }).ToArray(),
            ["totalItems"] = cart.TotalItems,
            ["subTotal"] = Convert.ToDouble(cart.SubTotal),
            ["discountAmount"] = Convert.ToDouble(cart.DiscountAmount),
            ["totalAmount"] = Convert.ToDouble(cart.TotalAmount)
        };
    }

    public IDictionary<string, object> addToCart(string productId, int quantity)
    {
        if (!Guid.TryParse(productId, out var id))
        {
            throw new ArgumentException($"Invalid productId GUID: '{productId}'.");
        }

        var cart = sender.Send(new AddToCartCommand(id, quantity), cancellationToken).GetAwaiter().GetResult();
        return new Dictionary<string, object>
        {
            ["totalItems"] = cart.TotalItems,
            ["subTotal"] = Convert.ToDouble(cart.SubTotal),
            ["totalAmount"] = Convert.ToDouble(cart.TotalAmount)
        };
    }

    public IDictionary<string, object> updateCartItem(string cartItemId, int quantity)
    {
        if (!Guid.TryParse(cartItemId, out var id))
        {
            throw new ArgumentException($"Invalid cartItemId GUID: '{cartItemId}'.");
        }

        var cart = sender.Send(new UpdateCartItemCommand(id, quantity), cancellationToken).GetAwaiter().GetResult();
        return new Dictionary<string, object>
        {
            ["totalItems"] = cart.TotalItems,
            ["subTotal"] = Convert.ToDouble(cart.SubTotal),
            ["totalAmount"] = Convert.ToDouble(cart.TotalAmount)
        };
    }

    public IDictionary<string, object> applyCoupon(string code)
    {
        var cart = sender.Send(new ApplyCouponCommand(code), cancellationToken).GetAwaiter().GetResult();
        return new Dictionary<string, object>
        {
            ["subTotal"] = Convert.ToDouble(cart.SubTotal),
            ["discountAmount"] = Convert.ToDouble(cart.DiscountAmount),
            ["totalAmount"] = Convert.ToDouble(cart.TotalAmount)
        };
    }

    public IDictionary<string, object> prepareCheckout(IDictionary<string, object> options)
    {
        var userId = currentUser.UserGuid
            ?? throw new UnauthorizedAccessException("User must be authenticated to prepare checkout.");

        var recipientName = GetString(options, "recipientName");
        var phone = GetString(options, "phone");
        var address = GetString(options, "address");
        var notes = GetString(options, "notes");

        if (string.IsNullOrWhiteSpace(recipientName) ||
            string.IsNullOrWhiteSpace(phone) ||
            string.IsNullOrWhiteSpace(address))
        {
            throw new ArgumentException("recipientName, phone, and address are required to prepare checkout.");
        }

        var cart = sender.Send(new GetCartQuery(), cancellationToken).GetAwaiter().GetResult();
        if (cart.Items.Count == 0)
        {
            throw new InvalidOperationException("Cart is empty. Add products before preparing checkout.");
        }

        var token = Guid.NewGuid().ToString("N");
        var expiresAt = DateTimeOffset.UtcNow.AddMinutes(5);
        var itemsSummary = string.Join(", ", cart.Items.Select(i => $"{i.ProductName} x{i.Quantity}"));
        var summary = $"Gồm {cart.TotalItems} sản phẩm ({itemsSummary}) — Tổng tiền: {cart.TotalAmount:N0} VNĐ — Giao tới: {recipientName} ({phone}), {address}.";

        var pending = new PendingCheckoutState(
            ConfirmationToken: token,
            UserId: userId,
            ShippingRecipientName: recipientName.Trim(),
            ShippingPhone: phone.Trim(),
            ShippingAddress: address.Trim(),
            Notes: notes?.Trim(),
            TotalAmount: cart.TotalAmount,
            Summary: summary,
            ExpiresAt: expiresAt);

        sessionStore.SavePendingCheckoutAsync(pending, cancellationToken).GetAwaiter().GetResult();

        return new Dictionary<string, object>
        {
            ["confirmationToken"] = token,
            ["totalAmount"] = Convert.ToDouble(cart.TotalAmount),
            ["expiresInSeconds"] = 300,
            ["summary"] = summary
        };
    }

    private static string? GetString(IDictionary<string, object>? dict, string key) =>
        dict is not null && dict.TryGetValue(key, out var val) && val is not null
            ? val.ToString()
            : null;

    private static int? GetInt(IDictionary<string, object>? dict, string key)
    {
        if (dict is null || !dict.TryGetValue(key, out var val) || val is null)
        {
            return null;
        }

        return int.TryParse(val.ToString(), out var parsed) ? parsed : Convert.ToInt32(val);
    }

    private static decimal? GetDecimal(IDictionary<string, object>? dict, string key)
    {
        if (dict is null || !dict.TryGetValue(key, out var val) || val is null)
        {
            return null;
        }

        return decimal.TryParse(val.ToString(), out var parsed) ? parsed : Convert.ToDecimal(val);
    }
}
