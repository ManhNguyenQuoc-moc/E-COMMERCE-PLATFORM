namespace EcommercePlatform.Infrastructure.Services.Ai;

public static class ShopApiDocsProvider
{
    public const string TypeScriptApiDocs = """
        declare const shop: {
          // Tìm kiếm sản phẩm (trả về mảng tối đa 50 sản phẩm gọn)
          searchProducts(params?: {
            search?: string;
            minPrice?: number;
            maxPrice?: number;
            page?: number;
            size?: number;
          }): Array<{
            id: string;
            name: string;
            sku: string;
            price: number;
            stockQuantity: number;
            categoryName: string;
          }>;

          // Lấy điểm đánh giá trung bình & số lượt đánh giá của 1 sản phẩm
          getProductRating(productId: string): {
            productId: string;
            averageRating: number;
            totalReviews: number;
          };

          // Xem giỏ hàng hiện tại của user đang đăng nhập
          getCart(): {
            items: Array<{
              cartItemId: string;
              productId: string;
              productName: string;
              unitPrice: number;
              quantity: number;
              lineTotal: number;
            }>;
            totalItems: number;
            subTotal: number;
            discountAmount: number;
            totalAmount: number;
          };

          // Thêm sản phẩm vào giỏ hàng
          addToCart(productId: string, quantity: number): {
            totalItems: number;
            subTotal: number;
            totalAmount: number;
          };

          // Cập nhật số lượng 1 item trong giỏ (quantity = 0 để xóa)
          updateCartItem(cartItemId: string, quantity: number): {
            totalItems: number;
            subTotal: number;
            totalAmount: number;
          };

          // Áp dụng mã giảm giá (coupon) vào giỏ hàng
          applyCoupon(code: string): {
            subTotal: number;
            discountAmount: number;
            totalAmount: number;
          };

          // Chuẩn bị bản nháp đơn hàng để khách xác nhận (KHÔNG chốt đơn thật ngay)
          prepareCheckout(params: {
            recipientName: string;
            phone: string;
            address: string;
            notes?: string;
          }): {
            confirmationToken: string;
            totalAmount: number;
            expiresInSeconds: number;
            summary: string;
          };
        };
        """;
}
