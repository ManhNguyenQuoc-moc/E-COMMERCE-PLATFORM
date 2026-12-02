using System.ComponentModel;
using EcommercePlatform.Application.Common.Interfaces;
using EcommercePlatform.Infrastructure.Services.Ai;
using ModelContextProtocol.Server;

namespace EcommercePlatform.Api.Mcp;

[McpServerToolType]
public sealed class ShopMcpTools(ICodeSandboxExecutor sandboxExecutor)
{
    [McpServerTool(Name = "get_shop_api_docs")]
    [Description("Trả về tài liệu TypeScript (.d.ts) siêu gọn mô tả các hàm JavaScript `shop.*` có thể gọi trong `run_shop_code`.")]
    public string GetShopApiDocs() => ShopApiDocsProvider.TypeScriptApiDocs;

    [McpServerTool(Name = "run_shop_code")]
    [Description("Chạy 1 đoạn JavaScript trong Sandbox an toàn (có sẵn object `shop`) để tìm kiếm/lọc sản phẩm, kiểm tra rating, thao tác giỏ hàng, áp mã giảm giá hoặc gọi `shop.prepareCheckout(...)`. Luôn dùng `return` để trả kết quả gọn nhẹ.")]
    public async Task<string> RunShopCodeAsync(
        [Description("Đoạn mã JavaScript thuần (không cần async/await vì các hàm `shop.*` chạy đồng bộ trong Sandbox), kết thúc bằng `return ...;`.")]
        string code,
        CancellationToken cancellationToken = default)
    {
        var result = await sandboxExecutor.ExecuteAsync(code, cancellationToken);
        return result.Success
            ? result.OutputJson
            : $"{{\"success\":false,\"error\":\"{(result.ErrorMessage ?? "Unknown sandbox error").Replace("\"", "'")}\"}}";
    }
}
