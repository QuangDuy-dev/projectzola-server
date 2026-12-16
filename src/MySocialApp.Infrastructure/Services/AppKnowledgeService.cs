using System.Collections.Concurrent;
using MySocialApp.Application.Interfaces;

namespace MySocialApp.Infrastructure.Services;

public class AppKnowledgeService : IAppKnowledgeService
{
    private static readonly ConcurrentDictionary<string, string> KnowledgeCache = new();
    private static bool _initialized = false;
    private static readonly object InitLock = new();

    public AppKnowledgeService()
    {
        EnsureInitialized();
    }

    public string RouteCategory(string userMessage)
    {
        if (string.IsNullOrWhiteSpace(userMessage))
            return "General";

        var normalized = userMessage.ToLowerInvariant();

        // 1. Shipper keywords
        if (normalized.Contains("shipper") || normalized.Contains("giao hàng") ||
            normalized.Contains("nhận đơn") || normalized.Contains("đơn giao") ||
            normalized.Contains("lấy hàng") || normalized.Contains("vận chuyển") ||
            normalized.Contains("thu nhập giao") || normalized.Contains("phí ship") ||
            normalized.Contains("phí vận chuyển"))
        {
            return "Shipper";
        }

        // 2. ShopOwner keywords
        if (normalized.Contains("chủ shop") || normalized.Contains("chủ cửa hàng") ||
            normalized.Contains("shop owner") || normalized.Contains("đơn của shop") ||
            normalized.Contains("xác nhận đơn") || normalized.Contains("chuẩn bị hàng") ||
            normalized.Contains("sẵn sàng giao") || normalized.Contains("doanh thu shop") ||
            normalized.Contains("quản lý sản phẩm") || normalized.Contains("tồn kho"))
        {
            return "ShopOwner";
        }

        // 3. Shopping keywords
        if (normalized.Contains("giỏ hàng") || normalized.Contains("mua hàng") ||
            normalized.Contains("checkout") || normalized.Contains("thanh toán") ||
            normalized.Contains("đặt hàng") || normalized.Contains("sản phẩm") ||
            normalized.Contains("tìm sản phẩm") || normalized.Contains("tìm shop") ||
            normalized.Contains("hủy đơn") || normalized.Contains("huỷ đơn") ||
            normalized.Contains("đơn hàng") || normalized.Contains("danh mục") ||
            normalized.Contains("voucher") || normalized.Contains("mã giảm giá") ||
            normalized.Contains("khuyến mãi") || normalized.Contains("đánh giá"))
        {
            return "Shopping";
        }

        // 4. Social keywords
        if (normalized.Contains("bài viết") || normalized.Contains("đăng bài") ||
            normalized.Contains("post") || normalized.Contains("video") ||
            normalized.Contains("short") || normalized.Contains("follow") ||
            normalized.Contains("theo dõi") || normalized.Contains("like") ||
            normalized.Contains("thích") || normalized.Contains("dislike") ||
            normalized.Contains("bình luận") || normalized.Contains("comment") ||
            normalized.Contains("bảng tin") || normalized.Contains("feed") ||
            normalized.Contains("ảnh") || normalized.Contains("phóng to"))
        {
            return "Social";
        }

        // 5. Chat keywords
        if (normalized.Contains("tin nhắn") || normalized.Contains("nhắn tin") ||
            normalized.Contains("trò chuyện") || normalized.Contains("chat") ||
            normalized.Contains("cuộc trò chuyện") || normalized.Contains("conversation") ||
            normalized.Contains("đã đọc") || normalized.Contains("chưa đọc") ||
            normalized.Contains("gọi") || normalized.Contains("video call") ||
            normalized.Contains("webrtc") || normalized.Contains("nhóm"))
        {
            return "Chat";
        }

        // 6. Account & UI keywords
        if (normalized.Contains("tài khoản") || normalized.Contains("đăng nhập") ||
            normalized.Contains("đăng ký") || normalized.Contains("vai trò") ||
            normalized.Contains("role") || normalized.Contains("mật khẩu") ||
            normalized.Contains("admin") || normalized.Contains("jwt") ||
            normalized.Contains("otp") || normalized.Contains("menu") ||
            normalized.Contains("giao diện") || normalized.Contains("dark") ||
            normalized.Contains("sáng") || normalized.Contains("tối") ||
            normalized.Contains("thông báo"))
        {
            return "Account";
        }

        return "General";
    }

    public Task<string> GetRelevantKnowledgeAsync(string userMessage)
    {
        var category = RouteCategory(userMessage);

        var generalText = KnowledgeCache.TryGetValue("general", out var gen) ? gen : string.Empty;
        var categoryKey = category.ToLowerInvariant();

        if (categoryKey != "general" && KnowledgeCache.TryGetValue(categoryKey, out var catText))
        {
            return Task.FromResult($"{catText}\n\n{generalText}".Trim());
        }

        return Task.FromResult(generalText);
    }

    private static void EnsureInitialized()
    {
        if (_initialized) return;

        lock (InitLock)
        {
            if (_initialized) return;

            // Attempt to load from candidate directories
            var candidatePaths = new[]
            {
                Path.Combine(AppContext.BaseDirectory, "Chatbot", "Knowledge"),
                Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "src", "MySocialApp.Infrastructure", "Chatbot", "Knowledge")),
                Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "src", "MySocialApp.Infrastructure", "Chatbot", "Knowledge")),
                Path.Combine(Directory.GetCurrentDirectory(), "src", "MySocialApp.Infrastructure", "Chatbot", "Knowledge"),
                Path.Combine(Directory.GetCurrentDirectory(), "..", "src", "MySocialApp.Infrastructure", "Chatbot", "Knowledge"),
                Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "src", "MySocialApp.Infrastructure", "Chatbot", "Knowledge"),
                Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "..", "src", "MySocialApp.Infrastructure", "Chatbot", "Knowledge"),
                Path.Combine(Directory.GetCurrentDirectory(), "Chatbot", "Knowledge")
            };

            string? foundDir = null;
            foreach (var path in candidatePaths)
            {
                if (Directory.Exists(path))
                {
                    foundDir = path;
                    break;
                }
            }

            if (foundDir != null)
            {
                foreach (var file in Directory.GetFiles(foundDir, "*.md"))
                {
                    var rawName = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
                    var content = File.ReadAllText(file);
                    KnowledgeCache[rawName] = content;
                    var stripped = rawName.Replace("-", "").Replace("_", "");
                    KnowledgeCache[stripped] = content;
                }
            }

            // Fallback default knowledge if files are missing or incomplete
            EnsureFallback("general", "# Giới Thiệu Chung Về Zola.vn\n- Zola.vn là nền tảng Mạng xã hội kết hợp Thương mại điện tử đa cửa hàng (RESTful API + SignalR + SSE).\n- Điều hướng: Bấm nút ☰ ở góc trên bên trái để mở menu trượt (Cộng đồng, Mua sắm, Quản lý). Góc trên bên phải có Thanh tìm kiếm (⌘K), Nút chuyển Sáng/Tối, Giỏ hàng, Chuông thông báo và Avatar Menu.\n- Trợ lý AI trả lời theo dữ liệu và quy trình thật của Zola.vn, không tự ý thao tác thay người dùng.");
            EnsureFallback("social", "# Mạng Xã Hội (Social)\n- Bảng tin (/feed): Đăng bài viết kèm ảnh/video. Ảnh đơn hiển thị nguyên khung không bị crop; bấm vào ảnh để mở xem phóng to toàn màn hình (Lightbox).\n- Bình luận: Người dùng có thể thêm, sửa hoặc xóa bình luận của chính mình và thả Thích / Không thích cho từng bình luận.\n- Video ngắn (/shorts): Xem video dọc, tương tác và mở nhanh sản phẩm gắn kèm.");
            EnsureFallback("shopping", "# Mua Sắm, Voucher & Đặt Hàng (Shopping)\n- Tìm kiếm (/shop, /search): Lọc sản phẩm theo danh mục, từ khóa, cửa hàng. Trang chi tiết sản phẩm hiển thị đánh giá thực tế từ khách hàng (không có đánh giá ảo).\n- Giỏ hàng (/cart): Tự tách nhóm theo từng cửa hàng. Hiển thị rõ Tiền hàng, Phí ship dự kiến và ô nhập/chọn mã Voucher từ hệ thống Admin.\n- Phí vận chuyển: Nội thành (TP.HCM, Hà Nội, Đà Nẵng) 15.000₫; ngoại tỉnh 30.000₫; từ sản phẩm thứ 2 trong cùng shop +3.000₫/SP (phụ phí tối đa 20.000₫).\n- Đặt hàng & Hủy đơn (/orders): Theo dõi tiến trình 6 bước (Chờ duyệt -> Đã nhận -> Chuẩn bị -> Chờ lấy -> Đang giao -> Hoàn thành). Chỉ hủy được khi đơn ở trạng thái Pending (Chờ duyệt).");
            EnsureFallback("chat", "# Trò Chuyện & Gọi Thoại/Video (Chat)\n- Nhắn tin 1-1 và nhóm chat realtime qua SignalR (/chat).\n- Hỗ trợ gửi ảnh/video, ghi âm giọng nói, thả cảm xúc, trả lời (reply), ghim tin nhắn, tạo bình chọn (Poll) và gọi thoại / video call qua WebRTC.");
            EnsureFallback("shopowner", "# Kênh Chủ Cửa Hàng (ShopOwner - /shop-owner)\n- Quản lý sản phẩm (thêm, sửa, xóa, tồn kho) và thông tin cửa hàng.\n- Quy trình xử lý đơn: Xác nhận đơn (Confirm) -> Chuẩn bị hàng (Prepare) -> Sẵn sàng giao (ReadyForPickup -> WaitingForPickup) để Shipper nhận đơn.\n- Doanh thu tính trên các đơn đã giao thành công (Delivered).");
            EnsureFallback("shop-owner", KnowledgeCache.TryGetValue("shopowner", out var so) ? so : "# Chủ Cửa Hàng (ShopOwner)");
            EnsureFallback("shipper", "# Kênh Giao Hàng (Shipper - /shipper)\n- Xem các đơn ở trạng thái Chờ lấy hàng (WaitingForPickup) kèm mức phí ship thực tế (+15.000₫ nội thành, +30.000₫ ngoại tỉnh + phụ phí số lượng).\n- Quy trình giao: Nhận đơn (Claim) -> Bắt đầu giao (Shipping) -> Giao thành công (Delivered).\n- Thu nhập Shipper được cộng dồn từ phí vận chuyển của các đơn đã giao thành công.");
            EnsureFallback("account", "# Tài Khoản, Phân Quyền & Quản Trị (Account & Admin)\n- Đăng ký mới qua xác thực OTP Gmail (/register), đăng nhập bằng JWT (/login), quản lý phiên đăng nhập và đổi mật khẩu tại /profile.\n- Phân quyền: User, ShopOwner, Shipper, Admin.\n- Quản trị viên (/admin): Quản lý Người dùng, Bài viết, Cửa hàng, Đơn hàng, Sản phẩm & Danh mục, Doanh thu và Tab Voucher (tạo, sửa, bật/tắt, xóa mã giảm giá).");

            _initialized = true;
        }
    }

    private static void EnsureFallback(string key, string fallbackContent)
    {
        if (!KnowledgeCache.ContainsKey(key))
        {
            KnowledgeCache[key] = fallbackContent;
        }
    }
}
