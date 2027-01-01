using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Services;

public class CartService(AppDbContext db, SlotService slots, BookingService bookings, TimeProvider time)
{
    // ادغام سبد مهمان (localStorage) با سبد فعال کاربر واردشده
    public async Task<CartDto> MergeGuestCartAsync(int profileId, CartMergeDto dto, CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var cart = await GetOrCreateActiveCartAsync(profileId, now, ct);
        var warnings = new List<CartWarningDto>();

        // سبد فعال را کامل بارگذاری می‌کنیم تا تکراری‌ها تشخیص داده شوند
        if (!db.Entry(cart).Collection(c => c.Items).IsLoaded)
            await db.Entry(cart).Collection(c => c.Items).LoadAsync(ct);

        foreach (var input in dto.Items ?? new List<GuestCartItemDto>())
        {
            if (input.CourtId is int courtId && input.CourtId > 0)
                await MergeSlotAsync(cart, profileId, courtId, input, warnings, ct);
            else if (input.ProductId is int productId && input.ProductId > 0)
                await MergeProductAsync(cart, productId, input, warnings, ct);
            else
                warnings.Add(new CartWarningDto("INVALID_ITEM", "آیتم سبد خرید معتبر نیست"));
        }

        cart.ExpiresAt = now.AddDays(7);
        await db.SaveChangesAsync(ct);
        return await BuildCartDtoAsync(cart, warnings, ct);
    }

    public async Task<CartDto> GetAsync(int profileId, CancellationToken ct)
    {
        var cart = await db.Carts.Include(c => c.Items)
            .Where(c => c.PlayerProfileId == profileId && c.Status == CartStatus.Active)
            .OrderByDescending(c => c.Id).FirstOrDefaultAsync(ct);
        if (cart is null) return new CartDto(0, 0, new List<CartItemDto>(), new List<CartWarningDto>());
        return await BuildCartDtoAsync(cart, null, ct);
    }

    // پیش‌نمایش سبک هدر: بدون بررسی زندهٔ اسلات‌ها؛ قیمت‌ها از قیمت ثبت‌شدهٔ آیتم سبد
    public async Task<CartHeaderPreviewDto> HeaderPreviewAsync(int profileId, CancellationToken ct)
    {
        var cart = await db.Carts.AsNoTracking()
            .Where(c => c.PlayerProfileId == profileId && c.Status == CartStatus.Active)
            .OrderByDescending(c => c.Id)
            .Select(c => new
            {
                Items = c.Items.Select(i => new
                {
                    i.Id,
                    i.CourtId,
                    CourtName = i.Court != null ? i.Court.Name : null,
                    ClubName = i.Court != null ? i.Court.Club.Name : null,
                    i.ProductId,
                    ProductName = i.Product != null ? i.Product.Name : null,
                    ProductImageUrl = i.Product != null ? i.Product.ImageUrl : null,
                    i.StartTime,
                    i.EndTime,
                    i.Quantity,
                    i.QuotedPrice
                }).ToList()
            })
            .FirstOrDefaultAsync(ct);

        if (cart is null || cart.Items.Count == 0)
            return new CartHeaderPreviewDto(0, 0m, new List<CartHeaderItemDto>());

        var itemCount = cart.Items.Sum(i => i.Quantity);
        var subtotal = cart.Items.Sum(i => i.QuotedPrice * i.Quantity);
        var items = cart.Items
            .OrderByDescending(i => i.Id)
            .Take(4)
            .Select(i => i.CourtId is not null
                ? new CartHeaderItemDto(i.Id, "Slot", i.CourtName ?? "", null, i.ClubName,
                    i.StartTime, i.EndTime, 1, i.QuotedPrice, i.QuotedPrice)
                : new CartHeaderItemDto(i.Id, "Product", i.ProductName ?? "", i.ProductImageUrl, i.ClubName,
                    null, null, i.Quantity, i.QuotedPrice, i.QuotedPrice * i.Quantity))
            .ToList();

        return new CartHeaderPreviewDto(itemCount, subtotal, items);
    }

    public async Task<ServiceResult<CartRemoveResultDto>> RemoveItemAsync(int profileId, int itemId, CancellationToken ct)
    {
        var cart = await db.Carts.Include(c => c.Items)
            .Where(c => c.PlayerProfileId == profileId && c.Status == CartStatus.Active)
            .OrderByDescending(c => c.Id).FirstOrDefaultAsync(ct);
        if (cart is null) return ServiceResult<CartRemoveResultDto>.Fail(404, "CART_NOT_FOUND", "سبد خرید پیدا نشد");
        var item = cart.Items.FirstOrDefault(i => i.Id == itemId);
        if (item is null) return ServiceResult<CartRemoveResultDto>.Fail(404, "ITEM_NOT_FOUND", "آیتم در سبد خرید پیدا نشد");
        db.CartItems.Remove(item);
        cart.Items.Remove(item);
        await db.SaveChangesAsync(ct);
        var remaining = cart.Items.Sum(i => i.QuotedPrice * i.Quantity);
        return ServiceResult<CartRemoveResultDto>.Success(new CartRemoveResultDto(itemId, remaining));
    }

    // تغییر تعداد آیتم محصول در سبد (فقط محصول؛ اسلات تعداد ندارد)
    public async Task<ServiceResult<CartDto>> UpdateItemQuantityAsync(int profileId, int itemId, CartUpdateQuantityDto dto, CancellationToken ct)
    {
        var cart = await db.Carts.Include(c => c.Items)
            .Where(c => c.PlayerProfileId == profileId && c.Status == CartStatus.Active)
            .OrderByDescending(c => c.Id).FirstOrDefaultAsync(ct);
        if (cart is null) return ServiceResult<CartDto>.Fail(404, "CART_NOT_FOUND", "سبد خرید پیدا نشد");
        var item = cart.Items.FirstOrDefault(i => i.Id == itemId);
        if (item is null) return ServiceResult<CartDto>.Fail(404, "ITEM_NOT_FOUND", "آیتم در سبد خرید پیدا نشد");
        if (item.CourtId is > 0)
            return ServiceResult<CartDto>.Fail(400, "SLOT_QUANTITY_FIXED", "تعداد اسلات قابل تغییر نیست");
        if (dto.Quantity < 1 || dto.Quantity > 20)
            return ServiceResult<CartDto>.Fail(400, "INVALID_QUANTITY", "تعداد باید بین ۱ تا ۲۰ باشد");

        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == item.ProductId, ct);
        if (product is null || !product.IsActive)
            return ServiceResult<CartDto>.Fail(409, "PRODUCT_UNAVAILABLE", "این محصول دیگر در دسترس نیست");
        if (product.StockQuantity < dto.Quantity)
            return ServiceResult<CartDto>.Fail(409, "OUT_OF_STOCK", $"موجودی محصول {product.Name} فقط {product.StockQuantity} عدد است");

        item.Quantity = dto.Quantity;
        item.QuotedPrice = product.Price;
        await db.SaveChangesAsync(ct);

        var result = await BuildCartDtoAsync(cart, null, ct);
        return ServiceResult<CartDto>.Success(result);
    }

    // خالی کردن سبد (آیتم‌های اسلات: holdهای مرتبط آزاد می‌شوند؛ اینجا فقط آیتم حذف می‌شود)
    public async Task<ServiceResult<CartDto>> ClearAsync(int profileId, CancellationToken ct)
    {
        var cart = await db.Carts.Include(c => c.Items)
            .Where(c => c.PlayerProfileId == profileId && c.Status == CartStatus.Active)
            .OrderByDescending(c => c.Id).FirstOrDefaultAsync(ct);
        if (cart is null) return ServiceResult<CartDto>.Fail(404, "CART_NOT_FOUND", "سبد خرید پیدا نشد");

        db.CartItems.RemoveRange(cart.Items);
        cart.Items.Clear();
        await db.SaveChangesAsync(ct);

        return ServiceResult<CartDto>.Success(new CartDto(cart.Id, 0, new List<CartItemDto>(), new List<CartWarningDto>()));
    }

    // پیش‌نمایش/اعتبارسنجی سبد بدون ایجاد سفارش: قیمت و موجودی زنده + آماده‌بودن برای checkout
    public async Task<ServiceResult<CartPreviewDto>> PreviewAsync(int profileId, CancellationToken ct)
    {
        var cart = await db.Carts.Include(c => c.Items)
            .Where(c => c.PlayerProfileId == profileId && c.Status == CartStatus.Active)
            .OrderByDescending(c => c.Id).FirstOrDefaultAsync(ct);
        if (cart is null || cart.Items.Count == 0)
            return ServiceResult<CartPreviewDto>.Fail(409, "CART_EMPTY", "سبد خرید خالی است");

        var built = await BuildCartDtoAsync(cart, null, ct);
        var blockingCodes = new[] { "OUT_OF_STOCK", "PRICE_CHANGED", "SLOT_UNAVAILABLE", "INVALID_QUANTITY" };
        var hasBlocking = built.Warnings.Any(w => blockingCodes.Contains(w.Code));
        var productLines = built.Items.Where(i => i.Kind == "Product")
            .Select(i => new OrderItemDto(i.ProductId!.Value, i.ProductName!, i.Quantity, i.UnitPrice)).ToList();

        return ServiceResult<CartPreviewDto>.Success(new CartPreviewDto(built.Subtotal, built.Warnings,
            !hasBlocking && built.Subtotal > 0, productLines, null));
    }

    // Checkout صفراعتماد: قیمت، موجودی، وضعیت و آزادبودن اسلات‌ها داخل تراکنش از دیتابیس بازبینی می‌شوند
    public async Task<ServiceResult<CheckoutResultDto>> CheckoutAsync(int userId, int profileId, CheckoutDto dto, CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var cart = await db.Carts.Include(c => c.Items)
            .Where(c => c.PlayerProfileId == profileId && c.Status == CartStatus.Active)
            .OrderByDescending(c => c.Id).FirstOrDefaultAsync(ct);
        if (cart is null || cart.Items.Count == 0)
            return ServiceResult<CheckoutResultDto>.Fail(409, "CART_EMPTY", "سبد خرید خالی است");

        var slotItems = cart.Items.Where(i => i.CourtId is > 0).ToList();
        var productItems = cart.Items.Where(i => i.ProductId is > 0).ToList();
        if (slotItems.Count + productItems.Count != cart.Items.Count)
            return ServiceResult<CheckoutResultDto>.Fail(400, "INVALID_CART_ITEM", "یکی از آیتم‌های سبد خرید معتبر نیست");

        // بررسی یک باشگاه برای پرداخت یکجا (محصولات پلتفرم بدون باشگاه مجاز هستند)
        var clubIds = new HashSet<int>();
        foreach (var item in cart.Items)
            if (item.ClubId is int cid) clubIds.Add(cid);
        if (clubIds.Count > 1)
            return ServiceResult<CheckoutResultDto>.Fail(400, "MIXED_SELLERS",
                "برای پرداخت یکجا، همه اقلام باید متعلق به یک باشگاه باشند");
        var singleClubId = clubIds.Count == 1 ? clubIds.First() : (int?)null;

        // محصولات: فعال بودن، قیمت و موجودی زنده
        var productIds = productItems.Select(i => i.ProductId!.Value).Distinct().ToList();
        var products = await db.Products.Include(p => p.Club).Where(p => productIds.Contains(p.Id)).ToListAsync(ct);
        foreach (var item in productItems)
        {
            var product = products.FirstOrDefault(p => p.Id == item.ProductId);
            if (product is null || !product.IsActive || (product.Club is not null && (!product.Club.IsActive || product.Club.Status != ClubStatus.Approved)))
                return ServiceResult<CheckoutResultDto>.Fail(409, "PRODUCT_UNAVAILABLE", "یکی از محصولات سبد خرید دیگر در دسترس نیست");
            if (item.Quantity < 1)
                return ServiceResult<CheckoutResultDto>.Fail(400, "INVALID_QUANTITY", "تعداد محصول نامعتبر است");
            if (product.StockQuantity < item.Quantity)
                return ServiceResult<CheckoutResultDto>.Fail(409, "OUT_OF_STOCK", $"موجودی محصول {product.Name} کافی نیست");
            if (product.Price != item.QuotedPrice)
                return ServiceResult<CheckoutResultDto>.Fail(409, "PRICE_CHANGED",
                    $"قیمت محصول {product.Name} تغییر کرده است؛ لطفاً سبد خرید را دوباره بررسی کنید");
        }

        var hasProducts = productItems.Count > 0;
        var address = string.IsNullOrWhiteSpace(dto.DeliveryAddress) ? null : dto.DeliveryAddress.Trim();
        if (hasProducts && address is null)
            return ServiceResult<CheckoutResultDto>.Fail(400, "DELIVERY_ADDRESS_REQUIRED", "آدرس تحویل را وارد کنید");
        if (address is { Length: > 500 })
            return ServiceResult<CheckoutResultDto>.Fail(400, "VALIDATION_ERROR", "آدرس تحویل بیش از حد طولانی است");

        var order = new Order
        {
            UserId = userId,
            ClubId = singleClubId,
            Status = OrderStatus.Pending,
            DeliveryAddress = address,
            CreatedAt = now,
            RowVersion = new byte[8]
        };

        var holds = new List<CourtBooking>();
        var slotDetails = new List<(int CourtId, string CourtName)>();
        foreach (var item in slotItems)
        {
            if (item.StartTime is null)
                return ServiceResult<CheckoutResultDto>.Fail(400, "INVALID_SLOT", "زمان اسلات نامعتبر است");
            var expectedStart = DateTime.SpecifyKind(item.StartTime.Value, DateTimeKind.Utc);
            var expectedPrice = item.QuotedPrice;
            var holdResult = await bookings.CreateOrderCourtHoldAsync(profileId, item.CourtId!.Value,
                expectedStart, item.EndTime, expectedPrice, ct);
            if (!holdResult.Ok)
                return ServiceResult<CheckoutResultDto>.Fail(holdResult.Status, holdResult.Code!, holdResult.Message!);
            var booking = holdResult.Value!;
            var courtName = await db.Courts.Where(c => c.Id == item.CourtId).Select(c => c.Name).FirstOrDefaultAsync(ct) ?? "";
            holds.Add(booking);
            slotDetails.Add((item.CourtId!.Value, courtName));
            order.CourtSlots.Add(new OrderCourtSlot
            {
                CourtId = item.CourtId.Value,
                CourtBooking = booking,
                StartTime = booking.CourtTimeSlot?.StartTime ?? expectedStart,
                EndTime = booking.CourtTimeSlot?.EndTime ?? expectedStart,
                Price = booking.TotalPrice
            });
        }

        foreach (var item in productItems)
        {
            var product = products.First(p => p.Id == item.ProductId);
            order.Items.Add(new OrderItem
            {
                ProductId = product.Id,
                Quantity = item.Quantity,
                UnitPrice = product.Price,
                TotalPrice = product.Price * item.Quantity
            });
        }

        order.TotalAmount = order.Items.Sum(i => i.TotalPrice) + order.CourtSlots.Sum(s => s.Price);
        db.Orders.Add(order);
        cart.Status = CartStatus.CheckedOut;
        cart.ExpiresAt = now;

        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException)
        {
            await tx.RollbackAsync(ct);
            return ServiceResult<CheckoutResultDto>.Fail(409, "SLOT_UNAVAILABLE", "یکی از زمان‌های انتخابی دیگر آزاد نیست؛ لطفاً سبد خرید را بررسی کنید");
        }

        var holdExpire = holds.Count == 0 ? (DateTime?)null : holds.Min(h => h.HoldExpiresAt);
        var slotDtos = order.CourtSlots.Select((s, index) => new OrderCourtSlotDto(s.CourtId,
            index < slotDetails.Count ? slotDetails[index].CourtName : "", s.CourtBookingId,
            s.StartTime, s.EndTime, s.Price)).ToList();
        return ServiceResult<CheckoutResultDto>.Success(new CheckoutResultDto(order.Id, order.Status, order.TotalAmount,
            order.DeliveryAddress, order.CreatedAt, holdExpire,
            order.Items.Select(i => new OrderItemDto(i.ProductId, products.First(p => p.Id == i.ProductId).Name, i.Quantity, i.UnitPrice)).ToList(),
            slotDtos));
    }

    private async Task MergeSlotAsync(Cart cart, int profileId, int courtId, GuestCartItemDto input,
        List<CartWarningDto> warnings, CancellationToken ct)
    {
        var court = await slots.GetBookableCourtAsync(courtId, ct);
        if (court is null)
        {
            warnings.Add(new CartWarningDto("SLOT_UNAVAILABLE", "این زمین پیدا نشد یا در دسترس نیست",
                courtId, input.Date, input.StartTime));
            return;
        }
        var (settings, tz) = await slots.GetTimingAsync(court.ClubId, ct);
        if (!TryParseSlotTime(input, tz, out var startUtc, out var localDate, out var localStart))
        {
            warnings.Add(new CartWarningDto("INVALID_SLOT", "تاریخ یا ساعت اسلات معتبر نیست",
                courtId, input.Date, input.StartTime));
            return;
        }

        var existing = cart.Items.FirstOrDefault(i => i.CourtId == courtId && i.StartTime == startUtc);
        var daySlots = await slots.GetSlotsAsync(court, settings, tz, localDate, ct);
        var live = daySlots.FirstOrDefault(s => SlotService.ToUtc(s.StartTime) == startUtc);
        var dateText = localDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var startText = localStart.ToString("HH:mm", CultureInfo.InvariantCulture);
        if (live is null || !live.Available)
        {
            if (existing is not null)
            {
                db.CartItems.Remove(existing);
                cart.Items.Remove(existing);
            }
            warnings.Add(new CartWarningDto("SLOT_UNAVAILABLE", $"این زمان برای زمین {court.Name} دیگر آزاد نیست",
                courtId, dateText, startText));
            return;
        }

        if (input.UnitPrice.HasValue && input.UnitPrice.Value != live.Price)
        {
            warnings.Add(new CartWarningDto("PRICE_CHANGED", $"قیمت زمین {court.Name} تغییر کرده است",
                courtId, dateText, startText));
        }
        if (existing is not null)
        {
            if (existing.QuotedPrice != live.Price)
                warnings.Add(new CartWarningDto("PRICE_CHANGED", $"قیمت زمین {court.Name} تغییر کرده است",
                    courtId, dateText, startText));
            existing.StartTime = startUtc;
            existing.EndTime = SlotService.ToUtc(live.EndTime);
            existing.QuotedPrice = live.Price;
            existing.ClubId = court.ClubId;
        }
        else
        {
            cart.Items.Add(new CartItem
            {
                CourtId = courtId,
                ClubId = court.ClubId,
                StartTime = startUtc,
                EndTime = SlotService.ToUtc(live.EndTime),
                Quantity = 1,
                QuotedPrice = live.Price,
                IsActive = true
            });
        }
    }

    private async Task MergeProductAsync(Cart cart, int productId, GuestCartItemDto input,
        List<CartWarningDto> warnings, CancellationToken ct)
    {
        var product = await db.Products.Include(p => p.Club).FirstOrDefaultAsync(p => p.Id == productId, ct);
        if (product is null || !product.IsActive || (product.Club is not null && (!product.Club.IsActive || product.Club.Status != ClubStatus.Approved)))
        {
            var stale = cart.Items.FirstOrDefault(i => i.ProductId == productId);
            if (stale is not null) { db.CartItems.Remove(stale); cart.Items.Remove(stale); }
            warnings.Add(new CartWarningDto("OUT_OF_STOCK", "این محصول دیگر در دسترس نیست", ProductId: productId));
            return;
        }
        if (input.Quantity < 1)
        {
            warnings.Add(new CartWarningDto("INVALID_QUANTITY", "تعداد محصول باید حداقل ۱ باشد", ProductId: productId));
            return;
        }

        var existing = cart.Items.FirstOrDefault(i => i.ProductId == productId);
        var currentlyInCart = existing?.Quantity ?? 0;
        var desired = currentlyInCart + input.Quantity;
        if (product.StockQuantity <= 0)
        {
            if (existing is not null) { db.CartItems.Remove(existing); cart.Items.Remove(existing); }
            warnings.Add(new CartWarningDto("OUT_OF_STOCK", $"موجودی محصول {product.Name} تمام شده است", ProductId: productId));
            return;
        }
        var capped = Math.Min(desired, product.StockQuantity);
        if (desired > product.StockQuantity)
            warnings.Add(new CartWarningDto("OUT_OF_STOCK", $"موجودی محصول {product.Name} فقط {product.StockQuantity} عدد است", ProductId: productId));

        if (input.UnitPrice.HasValue && input.UnitPrice.Value != product.Price)
            warnings.Add(new CartWarningDto("PRICE_CHANGED", $"قیمت محصول {product.Name} تغییر کرده است", ProductId: productId));
        if (existing is not null && existing.QuotedPrice != product.Price)
            warnings.Add(new CartWarningDto("PRICE_CHANGED", $"قیمت محصول {product.Name} تغییر کرده است", ProductId: productId));

        if (existing is not null)
        {
            existing.Quantity = capped;
            existing.QuotedPrice = product.Price;
            existing.ClubId = product.ClubId;
        }
        else
        {
            cart.Items.Add(new CartItem
            {
                ProductId = product.Id,
                ClubId = product.ClubId,
                Quantity = capped,
                QuotedPrice = product.Price,
                IsActive = true
            });
        }
    }

    private async Task<Cart> GetOrCreateActiveCartAsync(int profileId, DateTime now, CancellationToken ct)
    {
        var cart = await db.Carts.Include(c => c.Items)
            .Where(c => c.PlayerProfileId == profileId && c.Status == CartStatus.Active)
            .OrderByDescending(c => c.Id).FirstOrDefaultAsync(ct);
        if (cart is not null) return cart;
        cart = new Cart { PlayerProfileId = profileId, Status = CartStatus.Active, CreatedAt = now, ExpiresAt = now.AddDays(7) };
        db.Carts.Add(cart);
        await db.SaveChangesAsync(ct);
        return cart;
    }

    private async Task<CartDto> BuildCartDtoAsync(Cart cart, List<CartWarningDto>? initialWarnings, CancellationToken ct)
    {
        var warnings = initialWarnings is null ? new List<CartWarningDto>() : new List<CartWarningDto>(initialWarnings);
        var items = new List<CartItemDto>();
        var subtotal = 0m;

        var productIds = cart.Items.Where(i => i.ProductId is > 0).Select(i => i.ProductId!.Value).Distinct().ToList();
        var products = await db.Products.AsNoTracking().Include(p => p.Club).Where(p => productIds.Contains(p.Id)).ToListAsync(ct);
        var courtIds = cart.Items.Where(i => i.CourtId is > 0).Select(i => i.CourtId!.Value).Distinct().ToList();
        var courts = await db.Courts.AsNoTracking().Include(c => c.Club).Include(c => c.Club.City).Where(c => courtIds.Contains(c.Id)).ToListAsync(ct);

        foreach (var item in cart.Items.OrderBy(i => i.Id))
        {
            if (item.CourtId is int courtId)
            {
                var court = courts.FirstOrDefault(c => c.Id == courtId);
                var courtName = court?.Name;
                var cityName = court?.Club?.City?.Name;
                var clubName = court?.Club?.Name;
                var startUtc = item.StartTime;
                var endUtc = item.EndTime;
                var available = true;
                string? warnCode = null;
                string? warnMsg = null;
                var livePrice = item.QuotedPrice;
                var dateText = (string?)null;
                string? startText = null, endText = null;
                if (startUtc is not null && court is not null)
                {
                    var (settings, tz) = await slots.GetTimingAsync(court.ClubId, ct);
                    var localStart = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(startUtc.Value, DateTimeKind.Utc), tz);
                    dateText = localStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    startText = localStart.ToString("HH:mm", CultureInfo.InvariantCulture);
                    endText = endUtc is null ? null : TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(endUtc.Value, DateTimeKind.Utc), tz).ToString("HH:mm", CultureInfo.InvariantCulture);
                    var bookable = await slots.GetBookableCourtAsync(courtId, ct);
                    if (bookable is null)
                    {
                        available = false; warnCode = "SLOT_UNAVAILABLE"; warnMsg = "این زمین در دسترس نیست";
                    }
                    else
                    {
                        var daySlots = await slots.GetSlotsAsync(bookable, settings, tz, localStart.Date, ct);
                        var live = daySlots.FirstOrDefault(s => SlotService.ToUtc(s.StartTime) == startUtc.Value);
                        if (live is null || !live.Available)
                        {
                            available = false; warnCode = "SLOT_UNAVAILABLE"; warnMsg = $"این زمان برای زمین {courtName} دیگر آزاد نیست";
                        }
                        else
                        {
                            livePrice = live.Price;
                            if (item.QuotedPrice != live.Price)
                            {
                                warnCode = "PRICE_CHANGED"; warnMsg = $"قیمت زمین {courtName} تغییر کرده است";
                            }
                        }
                    }
                }
                else
                {
                    available = false; warnCode = "SLOT_UNAVAILABLE"; warnMsg = "این زمین پیدا نشد";
                }

                var lineTotal = livePrice * 1;
                subtotal += available ? lineTotal : 0;
                var dto = new CartItemDto(item.Id, "Slot", courtId, courtName, cityName, null, null, null,
                    item.ClubId, clubName, dateText, startUtc, endUtc, startText, endText,
                    1, livePrice, item.QuotedPrice, lineTotal, available, warnCode, warnMsg);
                items.Add(dto);
                if (!available || warnCode is not null)
                    warnings.Add(new CartWarningDto(warnCode ?? "SLOT_UNAVAILABLE", warnMsg ?? "این زمان قابل رزرو نیست",
                        courtId, dateText, startText));
            }
            else if (item.ProductId is int productId)
            {
                var product = products.FirstOrDefault(p => p.Id == productId);
                var available = true;
                string? warnCode = null, warnMsg = null;
                var price = product?.Price ?? item.QuotedPrice;
                if (product is null || !product.IsActive)
                {
                    available = false; warnCode = "OUT_OF_STOCK"; warnMsg = "این محصول دیگر در دسترس نیست";
                }
                else if (product.StockQuantity < item.Quantity)
                {
                    if (product.StockQuantity <= 0)
                    {
                        available = false; warnCode = "OUT_OF_STOCK"; warnMsg = $"موجودی محصول {product.Name} تمام شده است";
                    }
                    else
                    {
                        warnCode = "OUT_OF_STOCK"; warnMsg = $"موجودی محصول {product.Name} فقط {product.StockQuantity} عدد است";
                    }
                }
                else if (price != item.QuotedPrice)
                {
                    warnCode = "PRICE_CHANGED"; warnMsg = $"قیمت محصول {product.Name} تغییر کرده است";
                }
                var lineTotal = price * item.Quantity;
                if (available) subtotal += lineTotal;
                items.Add(new CartItemDto(item.Id, "Product", null, null, null, productId, product?.Name,
                    product?.ImageUrl, item.ClubId, product?.Club?.Name, null, null, null, null, null,
                    item.Quantity, price, item.QuotedPrice, lineTotal, available, warnCode, warnMsg));
                if (!available || warnCode is not null)
                    warnings.Add(new CartWarningDto(warnCode ?? "OUT_OF_STOCK", warnMsg ?? "این محصول قابل خرید نیست", ProductId: productId));
            }
        }

        if (cart.Id == 0) warnings.Clear();
        return new CartDto(cart.Id, subtotal, items, warnings);
    }

    private static bool TryParseSlotTime(GuestCartItemDto input, TimeZoneInfo tz,
        out DateTime startUtc, out DateTime localDate, out TimeOnly localStart)
    {
        startUtc = default;
        localDate = default;
        localStart = default;
        if (string.IsNullOrWhiteSpace(input.StartTime)) return false;
        var startRaw = input.StartTime.Trim();

        if (startRaw.Contains('T') && DateTime.TryParse(startRaw, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out var parsed))
        {
            if (parsed.Kind == DateTimeKind.Utc) startUtc = DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
            else if (parsed.Kind == DateTimeKind.Local) startUtc = parsed.ToUniversalTime();
            else startUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(parsed, DateTimeKind.Unspecified), tz);
            var local = TimeZoneInfo.ConvertTimeFromUtc(startUtc, tz);
            localDate = local.Date;
            localStart = TimeOnly.FromDateTime(local);
            return true;
        }

        if (!DateOnly.TryParseExact(input.Date?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return false;
        if (!TimeOnly.TryParseExact(startRaw, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            return false;
        localDate = date.ToDateTime(TimeOnly.MinValue).Date;
        localStart = time;
        var localDateTime = localDate.Add(time.ToTimeSpan());
        if (tz.IsInvalidTime(DateTime.SpecifyKind(localDateTime, DateTimeKind.Unspecified))) return false;
        startUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(localDateTime, DateTimeKind.Unspecified), tz);
        return true;
    }
}
