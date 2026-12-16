# Tài Khoản, Phân Quyền & Quản Trị (Account & Admin)
- **Đăng ký & Đăng nhập (`/register`, `/login`):** Đăng ký tài khoản mới cần xác thực mã OTP gửi qua Gmail; đăng nhập sử dụng JWT Bearer Token.
- **Tài khoản cá nhân (`/profile`):** Cập nhật hồ sơ, đổi mật khẩu và quản lý/thu hồi các phiên đăng nhập đang hoạt động.
- **Phân quyền 4 vai trò:** `User` (Người dùng), `ShopOwner` (Chủ Shop), `Shipper` (Người giao hàng), `Admin` (Quản trị viên).
- **Quản trị viên (`/admin`):** Quản lý Người dùng, Bài viết, Cửa hàng, Đơn hàng, Sản phẩm & Danh mục, Doanh thu toàn sàn và **Tab Voucher** (Tạo mới, Sửa, Bật/Tắt, Xóa mã giảm giá áp dụng trực tiếp trong Giỏ hàng).
