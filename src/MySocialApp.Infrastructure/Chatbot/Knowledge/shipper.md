# Kênh Giao Hàng (Shipper - `/shipper`)
- **Nhận đơn chờ lấy:** Shipper xem danh sách các đơn hàng ở trạng thái `WaitingForPickup` (Chờ lấy hàng), thấy rõ địa chỉ lấy, địa chỉ giao và **tiền phí ship thực tế** (`+15.000₫` nội thành hoặc `+30.000₫` ngoại tỉnh + phụ phí số lượng).
- **Quy trình giao hàng:**
  1. Bấm **Nhận giao đơn này (Claim)**.
  2. Chuyển trạng thái sang **Đang giao (Shipping)** khi bắt đầu di chuyển.
  3. Xác nhận **Hoàn thành (Delivered)** khi giao tận tay người mua.
- **Thu nhập Shipper:** Tự động tổng hợp từ phí vận chuyển (`ShippingFee`) của các đơn đã giao thành công.
