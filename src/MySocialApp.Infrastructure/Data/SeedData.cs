using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MySocialApp.Application.Interfaces;
using MySocialApp.Domain.Entities;
using MySocialApp.Domain.Enums;

namespace MySocialApp.Infrastructure.Data;

public static class SeedData
{
    public static void Initialize(MySocialAppDbContext context)
    {
        if (context.Users.Any()) return;

        var hasher = new PasswordHasher<User>();

        // Create users
        var admin = new User
        {
            Id = Guid.NewGuid(),
            Username = "admin",
            Email = "admin@mysocialapp.com",
            DisplayName = "Administrator",
            Role = UserRole.Admin,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        admin.PasswordHash = hasher.HashPassword(admin, "Admin@123");

        var user = new User
        {
            Id = Guid.NewGuid(),
            Username = "user1",
            Email = "user1@mysocialapp.com",
            DisplayName = "Regular User",
            Bio = "Just a regular user",
            Role = UserRole.User,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        user.PasswordHash = hasher.HashPassword(user, "User@123");

        var shopOwner = new User
        {
            Id = Guid.NewGuid(),
            Username = "shopowner1",
            Email = "shop@mysocialapp.com",
            DisplayName = "Shop Owner",
            Role = UserRole.ShopOwner,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        shopOwner.PasswordHash = hasher.HashPassword(shopOwner, "Shop@123");

        var shipper = new User
        {
            Id = Guid.NewGuid(),
            Username = "shipper1",
            Email = "shipper@mysocialapp.com",
            DisplayName = "Shipper",
            Role = UserRole.Shipper,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        shipper.PasswordHash = hasher.HashPassword(shipper, "Shipper@123");

        context.Users.AddRange(admin, user, shopOwner, shipper);

        // Categories
        var electronics = new Category
        {
            Id = Guid.NewGuid(),
            Name = "Điện tử",
            Description = "Thiết bị điện tử và công nghệ chính hãng",
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        var phones = new Category
        {
            Id = Guid.NewGuid(),
            Name = "Điện thoại",
            Description = "Điện thoại thông minh và phụ kiện",
            ParentCategoryId = electronics.Id,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        var fashion = new Category
        {
            Id = Guid.NewGuid(),
            Name = "Thời trang",
            Description = "Quần áo và phụ kiện thời trang",
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        var accessories = new Category
        {
            Id = Guid.NewGuid(),
            Name = "Phụ kiện",
            Description = "Tai nghe, balo và phụ kiện tiện ích",
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        context.Categories.AddRange(electronics, phones, fashion, accessories);

        // Shop
        var shop = new Shop
        {
            Id = Guid.NewGuid(),
            OwnerId = shopOwner.Id,
            Name = "Zola Tech Official",
            Description = "Gian hàng công nghệ & phụ kiện chính hãng trên Zola.vn",
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        context.Shops.Add(shop);

        // Products
        var product1 = new Product
        {
            Id = Guid.NewGuid(),
            ShopId = shop.Id,
            Name = "Điện thoại iPhone 16 Pro Max 256GB",
            Description = "Chip A18 Pro mạnh mẽ, màn hình Super Retina XDR 6.9 inch, bảo hành chính hãng 12 tháng tại Zola.vn.",
            Price = 32990000m,
            Stock = 50,
            Sku = "PHONE-001",
            CategoryId = phones.Id,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        var product2 = new Product
        {
            Id = Guid.NewGuid(),
            ShopId = shop.Id,
            Name = "Áo thun Cotton Premium Zola",
            Description = "Chất liệu Cotton 100% co giãn 4 chiều thoáng mát, form dáng hiện đại trẻ trung.",
            Price = 249000m,
            Stock = 100,
            Sku = "FASHION-001",
            CategoryId = fashion.Id,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        var product3 = new Product
        {
            Id = Guid.NewGuid(),
            ShopId = shop.Id,
            Name = "Tai nghe Chống Ồn Zola SoundPro ANC",
            Description = "Chống ồn chủ động 40dB, pin 36 giờ, sạc nhanh USB-C, âm thanh Hi-Res sống động.",
            Price = 1490000m,
            Stock = 35,
            Sku = "AUDIO-001",
            CategoryId = accessories.Id,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        var product4 = new Product
        {
            Id = Guid.NewGuid(),
            ShopId = shop.Id,
            Name = "Balo Laptop Chống Nước Zola Urban 15.6\"",
            Description = "Ngăn chống sốc dày dặn, chất liệu vải trượt nước cao cấp, phù hợp đi học và đi làm.",
            Price = 590000m,
            Stock = 40,
            Sku = "BAG-001",
            CategoryId = accessories.Id,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        context.Products.AddRange(product1, product2, product3, product4);

        // Posts
        var post = new Post
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            Content = "Xin chào mọi người! Đây là bài viết đầu tiên của mình trên Zola.vn!",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        context.Posts.Add(post);

        // Comment
        var comment = new Comment
        {
            Id = Guid.NewGuid(),
            PostId = post.Id,
            UserId = shopOwner.Id,
            Content = "Chào mừng bạn đến với cộng đồng Zola.vn!",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        context.Comments.Add(comment);

        // ShipperProfile
        var shipperProfile = new ShipperProfile
        {
            Id = Guid.NewGuid(),
            UserId = shipper.Id,
            Phone = "0901234567",
            VehicleType = "Motorcycle",
            VehiclePlate = "59-X1 12345",
            IsAvailable = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        context.ShipperProfiles.Add(shipperProfile);

        context.SaveChanges();
    }

    private static async Task<string?> EnsureSeedImageUrlAsync(
        IMediaStorageService mediaStorage,
        string resourceFileName,
        string storageKey)
    {
        try
        {
            bool exists = false;
            try
            {
                exists = await mediaStorage.ExistsAsync(storageKey);
            }
            catch
            {
                exists = false;
            }

            if (!exists)
            {
                var assembly = typeof(SeedData).Assembly;
                var resourceName = $"MySocialApp.Infrastructure.Data.SeedAssets.{resourceFileName}";
                await using var stream = assembly.GetManifestResourceStream(resourceName);
                if (stream == null) return null;

                await mediaStorage.UploadAsync(stream, storageKey, "image/png");
            }

            return mediaStorage.GetUrl(storageKey);
        }
        catch
        {
            return null;
        }
    }

    public static async Task UpgradeLegacySeedDataAsync(
        MySocialAppDbContext context,
        IMediaStorageService? mediaStorage = null)
    {
        bool changed = false;

        string? shopLogoUrl = null;
        string? phoneImgUrl = null;
        string? tshirtImgUrl = null;
        string? headphoneImgUrl = null;
        string? backpackImgUrl = null;

        if (mediaStorage != null)
        {
            shopLogoUrl = await EnsureSeedImageUrlAsync(mediaStorage, "seed-shop-logo.png", "avatars/seed-shop-logo.png");
            phoneImgUrl = await EnsureSeedImageUrlAsync(mediaStorage, "seed-phone.png", "products/images/seed-phone.png");
            tshirtImgUrl = await EnsureSeedImageUrlAsync(mediaStorage, "seed-tshirt.png", "products/images/seed-tshirt.png");
            headphoneImgUrl = await EnsureSeedImageUrlAsync(mediaStorage, "seed-headphone.png", "products/images/seed-headphone.png");
            backpackImgUrl = await EnsureSeedImageUrlAsync(mediaStorage, "seed-backpack.png", "products/images/seed-backpack.png");
        }

        // Upgrade legacy English category names
        var categories = context.Categories.ToList();
        foreach (var cat in categories)
        {
            if (cat.Name == "Electronics") { cat.Name = "Điện tử"; cat.Description = "Thiết bị điện tử và công nghệ chính hãng"; changed = true; }
            else if (cat.Name == "Phones") { cat.Name = "Điện thoại"; cat.Description = "Điện thoại thông minh và phụ kiện"; changed = true; }
            else if (cat.Name == "Fashion") { cat.Name = "Thời trang"; cat.Description = "Quần áo và phụ kiện thời trang"; changed = true; }
        }

        // Upgrade legacy shop descriptions and missing/legacy avatars
        var shops = context.Shops.ToList();
        foreach (var shop in shops)
        {
            if (shop.Name == "Tech Store") { shop.Name = "Zola Tech Official"; changed = true; }
            if (shop.Description == "Your favorite tech store" || string.IsNullOrWhiteSpace(shop.Description))
            {
                shop.Description = "Gian hàng công nghệ & phụ kiện chính hãng trên Zola.vn";
                changed = true;
            }
            if (!string.IsNullOrWhiteSpace(shopLogoUrl) &&
                (string.IsNullOrWhiteSpace(shop.AvatarUrl) || shop.AvatarUrl.StartsWith("/storage/", StringComparison.OrdinalIgnoreCase)))
            {
                shop.AvatarUrl = shopLogoUrl;
                changed = true;
            }
        }

        // Upgrade legacy sample products with realistic Vietnamese names, VND prices, and R2/media images
        var products = context.Products.Include(p => p.Images).ToList();
        foreach (var prod in products)
        {
            string? targetImageUrl = null;
            if (prod.Name == "Sample Phone")
            {
                prod.Name = "Điện thoại iPhone 16 Pro Max 256GB";
                prod.Description = "Chip A18 Pro mạnh mẽ, màn hình Super Retina XDR 6.9 inch, bảo hành chính hãng 12 tháng tại Zola.vn.";
                if (prod.Price < 10000m) prod.Price = 32990000m;
                targetImageUrl = phoneImgUrl;
                changed = true;
            }
            else if (prod.Name == "Sample T-Shirt")
            {
                prod.Name = "Áo thun Cotton Premium Zola";
                prod.Description = "Chất liệu Cotton 100% co giãn 4 chiều thoáng mát, form dáng hiện đại trẻ trung.";
                if (prod.Price < 10000m) prod.Price = 249000m;
                targetImageUrl = tshirtImgUrl;
                changed = true;
            }
            else if (prod.Price < 1000m)
            {
                prod.Price = prod.Price * 25000m;
                changed = true;
            }

            var resolvedFallback = targetImageUrl
                ?? (prod.Name.Contains("Áo", StringComparison.OrdinalIgnoreCase)
                    ? tshirtImgUrl
                    : prod.Name.Contains("Tai nghe", StringComparison.OrdinalIgnoreCase)
                        ? headphoneImgUrl
                        : prod.Name.Contains("Balo", StringComparison.OrdinalIgnoreCase)
                            ? backpackImgUrl
                            : phoneImgUrl);

            if (!string.IsNullOrWhiteSpace(resolvedFallback))
            {
                if (prod.Images.Count == 0)
                {
                    context.ProductImages.Add(new ProductImage
                    {
                        Id = Guid.NewGuid(),
                        ProductId = prod.Id,
                        ImageUrl = resolvedFallback,
                        SortOrder = 0
                    });
                    changed = true;
                }
                else
                {
                    foreach (var img in prod.Images.Where(i => i.ImageUrl.StartsWith("/storage/", StringComparison.OrdinalIgnoreCase)))
                    {
                        img.ImageUrl = resolvedFallback;
                        changed = true;
                    }
                }
            }
        }

        // Upgrade legacy "Test video" post content
        var testPosts = context.Posts.Where(p => p.Content == "Test video" || p.Content == "Hello everyone! This is my first post on MySocialApp!").ToList();
        foreach (var post in testPosts)
        {
            if (post.Content == "Test video")
            {
                post.Content = "Video trải nghiệm Zola.vn";
                changed = true;
            }
            else if (post.Content == "Hello everyone! This is my first post on MySocialApp!")
            {
                post.Content = "Xin chào mọi người! Đây là bài viết đầu tiên của mình trên Zola.vn!";
                changed = true;
            }
        }

        if (changed)
        {
            await context.SaveChangesAsync();
        }
    }
}
