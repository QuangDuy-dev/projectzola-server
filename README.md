# MySocialApp (Zola) — Backend API

Backend nền tảng mạng xã hội + thương mại điện tử lai **TikTok + Zalo + Shopee + Chatbot AI**, xây dựng trên **ASP.NET Core (.NET 10)** theo kiến trúc Clean Architecture 4 lớp, phục vụ Web App, Mobile App và Desktop App.

---

## 1. Kiến trúc Cloud hiện tại (Production)

Hệ thống đã được triển khai hoàn chỉnh lên Cloud (hoạt động 24/7 độc lập):

| Thành phần | Nền tảng | Địa chỉ / Ghi chú |
| :--- | :--- | :--- |
| **Backend API (.NET 10 + SignalR + FFmpeg)** | **Railway** (Docker) | `https://projectzola-server-production.up.railway.app` (`/health` để kiểm tra) |
| **Database (PostgreSQL)** | **Neon** (`ap-southeast-1`) | Tự động cập nhật schema qua **EF Core Migrations** khi deploy |
| **Media & File (Ảnh / Video / Audio / File)** | **Cloudflare R2** | Object Storage chuẩn S3 (`S3MediaStorageService`), 0đ băng thông tải ra |
| **Web Frontend (React + Vite)** | **Cloudflare Workers** | `https://projectzola-frontend.qduy173.workers.dev` |
| **Gửi Email OTP** | **Google Apps Script** / **Brevo** / **SMTP** | Gửi qua HTTPS Webhook (không bị Railway chặn port SMTP) |

---

## 2. Yêu cầu hệ thống (Dành cho đồng đội mới)

- **.NET 10.0 SDK**: [Tải tại đây](https://dotnet.microsoft.com/download)
- **EF Core CLI** (để tạo Migration khi thêm bảng/cột mới):
  ```bash
  dotnet tool install --global dotnet-ef
  ```
- **Tài khoản Neon** (được mời vào Project Neon chung, hoặc xin trưởng nhóm tạo 1 nhánh DB riêng cho bạn).
- **Tùy chọn (Optional):**
  - **FFmpeg**: Dùng khi test nén video/tạo thumbnail ở máy local (`winget install Gyan.FFmpeg` trên Windows, `brew install ffmpeg` trên macOS). Mặc định `RequireFFmpeg = false` nên không cài vẫn chạy bình thường.
  - **Ollama**: Chỉ cần nếu bạn test tính năng Chatbot AI local (`http://localhost:11434`, model `qwen3.5:4b`).

---

## 3. Cài đặt & Chạy nhanh (5 phút)

### Bước 1: Clone repo
```bash
git clone https://github.com/QuangDuy-dev/projectzola-server.git
cd projectzola-server
```

### Bước 2: Tạo file cấu hình local (`appsettings.Development.json`)
> **Quan trọng:** File `appsettings.Development.json` nằm trong `.gitignore`. **Tuyệt đối không commit mật khẩu DB, R2 Key hay JWT Key lên GitHub!**

Copy từ file mẫu:
```powershell
# Windows PowerShell
Copy-Item src/MySocialApp.Api/appsettings.Example.json src/MySocialApp.Api/appsettings.Development.json
```
```bash
# macOS / Linux
cp src/MySocialApp.Api/appsettings.Example.json src/MySocialApp.Api/appsettings.Development.json
```

### Bước 3: Gắn chuỗi kết nối nhánh DB Neon của bạn (xem Mục 4)
Mở `src/MySocialApp.Api/appsettings.Development.json` và dán chuỗi kết nối nhánh Neon dev của bạn vào:
```json
{
  "Database": {
    "Provider": "PostgreSQL"
  },
  "ConnectionStrings": {
    "DefaultConnection": "postgresql://USER:PASSWORD@ep-your-dev-branch-pooler.ap-southeast-1.aws.neon.tech/neondb?sslmode=require&channel_binding=require"
  },
  "MediaStorage": {
    "Provider": "Local",
    "RootPath": "../storage",
    "BaseUrl": "/media"
  }
}
```
*(Khi dev local, để `MediaStorage.Provider = "Local"` để ảnh/video test lưu tạm trên máy bạn, không làm rác bucket R2 production).*

### Bước 4: Chạy Backend API
```bash
dotnet run --project src/MySocialApp.Api
```
Khi khởi động, hệ thống tự động:
1. Chạy toàn bộ **EF Core Migrations** (`context.Database.Migrate()`) vào nhánh Neon của bạn.
2. Seed dữ liệu & 4 tài khoản mẫu (`SeedData.Initialize()`).
3. Mở **Swagger UI** tại `http://localhost:5114/` và endpoint kiểm tra tại `http://localhost:5114/health`.

---

## 4. Hướng dẫn dùng Neon Database Branches (Bắt buộc đọc khi làm nhóm)

**Neon Branches** hoạt động giống như **`git branch` cho Database**: mỗi thành viên hoặc mỗi tính năng dùng **1 nhánh DB riêng biệt**, copy tức thì từ `main` mà không đụng vào dữ liệu người dùng thật.

### Quy trình 5 bước phát triển một tính năng mới

#### Bước 1: Tạo nhánh DB riêng trên Neon Console
1. Đăng nhập [console.neon.tech](https://console.neon.tech) -> chọn Project của nhóm -> mục **Branches** (cột trái).
2. Bấm **Create branch**:
   - **Branch name:** Đặt theo tên bạn hoặc tính năng (ví dụ: `dev-nam` hoặc `feat-livestream`).
   - **Parent branch:** `main`.
   - **Include data:** Chọn **Current data** (copy đủ bảng + dữ liệu thật để test sát thực tế) hoặc **Schema only** (chỉ copy cấu trúc bảng).
3. Bấm **Create new branch**.

#### Bước 2: Lấy chuỗi kết nối của nhánh đó
- Mở nhánh vừa tạo -> bấm **Connect** -> copy chuỗi `postgresql://...` -> dán vào `ConnectionStrings.DefaultConnection` trong `src/MySocialApp.Api/appsettings.Development.json`.

#### Bước 3: Code & tạo EF Core Migration (BẮT BUỘC nếu có thêm/sửa bảng hoặc cột)
> **Lưu ý quan trọng:** Nếu bạn thêm file mới trong `Entities/` (hoặc sửa/thêm cột) mà **chỉ `git push` ngay thì Neon `main` sẽ KHÔNG tự có bảng mới**. Bạn **bắt buộc** phải chạy lệnh `dotnet ef migrations add` ở bước 2 bên dưới trước khi push!

1. Luôn kéo code mới nhất trước khi tạo migration:
   ```bash
   git checkout main
   git pull origin main
   git checkout -b feat/ten-tinh-nang
   ```
2. Thêm/sửa Entity trong `src/MySocialApp.Domain/Entities/`, khai báo `DbSet<...>` trong `MySocialAppDbContext.cs`, sau đó chạy lệnh tạo Migration chuẩn PostgreSQL:
   ```bash
   dotnet ef migrations add <TenMigration> --project src/MySocialApp.Infrastructure --startup-project src/MySocialApp.Api
   ```
   *(Dự án đã có sẵn `PostgresDesignTimeDbContextFactory`, nên lệnh trên **luôn sinh migration chuẩn PostgreSQL** kể cả khi máy không cài SQL Server).*
3. Chạy `dotnet run --project src/MySocialApp.Api` -> EF Core sẽ **tự động tạo bảng/cột mới vào nhánh Neon `dev-...`** của bạn để test trước cho chắc chắn.

#### Bước 4: Đưa lên Production (Tự động 100%)
1. Commit code (bao gồm cả file migration mới trong `src/MySocialApp.Infrastructure/Migrations/`) và push nhánh Git lên GitHub -> tạo **Pull Request** vào `main`.
2. Khi PR được merge vào `main`:
   - **Railway** tự động build Docker image mới và deploy.
   - Khi container khởi động, `context.Database.Migrate()` sẽ **tự động chạy migration mới lên nhánh Neon `main`** (thêm bảng/cột mới mà **giữ nguyên 100% dữ liệu hiện có**).

#### Bước 5: Dọn dẹp nhánh Neon sau khi merge
- **Tuyệt đối không** copy/merge dữ liệu test từ nhánh dev vào `main`.
- Sau khi merge PR xong, vào Neon Console -> chọn nhánh `dev-...` của bạn -> bấm **Delete** (hoặc bấm **Reset from parent** để làm mới lại nhánh cho tính năng tiếp theo).

---

## 5. Tài khoản Seed Data mặc định

| Role | Username | Password | Email |
| :--- | :--- | :--- | :--- |
| **Admin** | `admin` | `Admin@123` | `admin@mysocialapp.com` |
| **User** | `user1` | `User@123` | `user1@mysocialapp.com` |
| **ShopOwner** | `shopowner1` | `Shop@123` | `shop@mysocialapp.com` |
| **Shipper** | `shipper1` | `Shipper@123` | `shipper@mysocialapp.com` |

---

## 6. Biến môi trường Production (Railway Variables)

Khi deploy trên Railway (Docker sử dụng [`Dockerfile`](./Dockerfile) và [`railway.json`](./railway.json)), cấu hình các biến môi trường sau (dùng `__` thay cho `:`):

```env
ASPNETCORE_ENVIRONMENT=Production
Database__Provider=PostgreSQL
ConnectionStrings__DefaultConnection=postgresql://... (nhánh Neon main)
Jwt__Key=<chuoi-bi-mat-toi-thieu-32-ky-tu>
Jwt__Issuer=MySocialApp
Jwt__Audience=MySocialApp
Cors__AllowedOrigins__0=https://projectzola-frontend.qduy173.workers.dev
Cors__AllowedOrigins__1=http://localhost:5173
MediaStorage__Provider=R2
MediaStorage__Endpoint=https://<CLOUDFLARE_ACCOUNT_ID>.r2.cloudflarestorage.com
MediaStorage__BucketName=<TEN_BUCKET_R2>
MediaStorage__AccessKey=<R2_ACCESS_KEY>
MediaStorage__SecretKey=<R2_SECRET_KEY>
MediaStorage__PublicBaseUrl=https://pub-xxxx.r2.dev
MediaStorage__Region=auto
Smtp__WebhookUrl=https://script.google.com/macros/s/.../exec
Smtp__WebhookSecret=<WEBHOOK_SECRET>
Smtp__SenderName=OTP sender
```

---

## 7. Kiểm thử (Tests)

Chạy toàn bộ Unit & Integration Tests:
```bash
dotnet test MySocialApp.slnx
```

---

## 8. Cấu trúc Project

```text
projectzola-server/
├── Dockerfile                        # Multi-stage .NET 10 + FFmpeg cho Railway
├── railway.json                      # Cấu hình build & healthcheck (/health)
├── MySocialApp.slnx
├── push-github.bat                   # Script push nhanh trên Windows
├── src/
│   ├── MySocialApp.Domain/           # Entities, Enums, Domain Interfaces
│   ├── MySocialApp.Application/      # DTOs, Service Interfaces, Business Logic, Options
│   ├── MySocialApp.Infrastructure/   # EF Core DbContext, PostgreSQL Migrations, R2 & Email Services
│   └── MySocialApp.Api/              # Controllers, SignalR Hub (/hubs/chat), Middleware, Program.cs
└── tests/
    └── MySocialApp.Tests/            # Unit & Integration Tests (xUnit)
```

---

## 9. Quy ước làm việc nhóm (Git Workflow)

1. Luôn tạo nhánh mới từ `main` trước khi code: `git checkout -b feat/<ten-tinh-nang>` hoặc `fix/<ten-loi>`.
2. Không commit file chứa mật khẩu (`appsettings.Development.json`, `.env`).
3. Luôn chạy `dotnet build` và `dotnet test` xanh trước khi tạo Pull Request.
4. Nếu có thêm EF Core Migration, **luôn `git pull origin main` trước khi chạy `dotnet ef migrations add`** để tránh xung đột `MySocialAppDbContextModelSnapshot.cs`.
