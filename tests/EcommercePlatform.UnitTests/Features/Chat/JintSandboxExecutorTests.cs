using System.Text.Json;
using EcommercePlatform.Application.Common.Interfaces;
using EcommercePlatform.Application.Common.Models;
using EcommercePlatform.Application.Features.Products.DTOs;
using EcommercePlatform.Application.Features.Products.Queries.GetProducts;
using EcommercePlatform.Domain.Enums;
using EcommercePlatform.Infrastructure.Services.Ai;
using MediatR;
using Moq;

namespace EcommercePlatform.UnitTests.Features.Chat;

public sealed class JintSandboxExecutorTests
{
    private readonly Mock<ISender> _senderMock = new();
    private readonly Mock<ICurrentUser> _currentUserMock = new();
    private readonly Mock<IChatSessionStore> _sessionStoreMock = new();

    private JintSandboxExecutor CreateExecutor() =>
        new(_senderMock.Object, _currentUserMock.Object, _sessionStoreMock.Object);

    [Fact]
    public async Task ExecuteAsync_ShouldFilterProductsInsideSandbox_AndReturnCompactJson()
    {
        var cheapId = Guid.NewGuid();
        var expensiveId = Guid.NewGuid();
        var outOfStockId = Guid.NewGuid();

        var products = new PaginatedList<ProductDto>(
            [
                new ProductDto(cheapId, null, "Skincare", "Serum Vitamin C", "Desc", "SKU-1", 250_000m, 10, ProductStatus.Active, DateTimeOffset.UtcNow, null),
                new ProductDto(expensiveId, null, "Skincare", "Kem Duong Cao Cap", "Desc", "SKU-2", 900_000m, 5, ProductStatus.Active, DateTimeOffset.UtcNow, null),
                new ProductDto(outOfStockId, null, "Skincare", "Sua Rua Mat", "Desc", "SKU-3", 150_000m, 0, ProductStatus.Active, DateTimeOffset.UtcNow, null)
            ],
            count: 3,
            pageNumber: 1,
            pageSize: 20);

        _senderMock
            .Setup(s => s.Send(It.IsAny<GetProductsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(products);

        var executor = CreateExecutor();
        const string script = """
            const list = shop.searchProducts({ maxPrice: 500000 });
            const inStock = list.filter(p => p.stockQuantity > 0 && p.price <= 500000);
            return { count: inStock.length, cheapestName: inStock[0].name };
            """;

        var result = await executor.ExecuteAsync(script);

        Assert.True(result.Success);
        using var doc = JsonDocument.Parse(result.OutputJson);
        Assert.Equal(1, doc.RootElement.GetProperty("count").GetInt32());
        Assert.Equal("Serum Vitamin C", doc.RootElement.GetProperty("cheapestName").GetString());
    }

    [Fact]
    public async Task ExecuteAsync_ShouldBlockInfiniteLoop()
    {
        var executor = CreateExecutor();

        var result = await executor.ExecuteAsync("while (true) {}");

        Assert.False(result.Success);
        Assert.NotNull(result.ErrorMessage);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldBlockDotNetClrAndFileSystemAccess()
    {
        var executor = CreateExecutor();

        var result = await executor.ExecuteAsync("return System.IO.File.ReadAllText('.env');");

        Assert.False(result.Success);
        Assert.Contains("error", result.ErrorMessage!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldReturnErrorMessage_WhenScriptHasRuntimeError()
    {
        var executor = CreateExecutor();

        var result = await executor.ExecuteAsync("return nonExistentVar.price;");

        Assert.False(result.Success);
        Assert.Contains("JavaScript runtime error", result.ErrorMessage!);
    }
}
