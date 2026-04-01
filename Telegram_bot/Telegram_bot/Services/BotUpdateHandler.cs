using System.Globalization;
using database;
using database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Services.Interfaces;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;

namespace Telegram_bot.Services;

/// <summary>
/// Общий обработчик апдейтов Telegram (используется и вебхуком, и long polling).
/// </summary>
public class BotUpdateHandler
{
    private readonly ITelegramBotClient _botClient;
    private readonly Appdatabase _db;
    private readonly IUserService _userService;
    private readonly long? _adminChatId;

    // Простейшее хранение корзины и шага оформления заказа в памяти по chatId
    private static readonly Dictionary<long, List<(Food food, int quantity)>> Carts = new();
    private static readonly Dictionary<long, OrderDraft> OrderDrafts = new();

    public BotUpdateHandler(
        ITelegramBotClient botClient,
        Appdatabase db,
        IUserService userService,
        IConfiguration configuration)
    {
        _botClient = botClient;
        _db = db;
        _userService = userService;
        var adminChatIdString = configuration["TelegramBot:AdminChatId"];
        if (long.TryParse(adminChatIdString, out var adminChatId))
        {
            _adminChatId = adminChatId;
        }
    }

    public async Task HandleUpdateAsync(Update update)
    {
        if (update.Type == UpdateType.Message && update.Message != null)
        {
            await HandleMessage(update.Message);
        }
        else if (update.Type == UpdateType.CallbackQuery && update.CallbackQuery != null)
        {
            await HandleCallback(update.CallbackQuery);
        }
    }

    private async Task HandleMessage(Message message)
    {
        var chatId = message.Chat.Id;
        var text = message.Text ?? string.Empty;

        // Проверяем, не находимся ли мы в процессе ввода адреса/подъезда/квартиры/домофона
        if (OrderDrafts.TryGetValue(chatId, out var draft) && draft.Step != OrderDraftStep.Completed)
        {
            await HandleOrderDraftInput(message, draft);
            return;
        }

        if (text == "/start")
        {
            await RegisterUserIfNeeded(message);
            await ShowMainMenu(chatId);
            return;
        }
        if (text.StartsWith("/help", StringComparison.OrdinalIgnoreCase))
        {
            await HandleHelpCommand(message);
            return;
        }
        if (text.StartsWith("/admin_orders", StringComparison.OrdinalIgnoreCase))
        {
            await HandleAdminOrdersCommand(message);
            return;
        }
        if (text.StartsWith("/report_today", StringComparison.OrdinalIgnoreCase))
        {
            await HandleReportTodayCommand(message);
            return;
        }
        if (text.StartsWith("/report_period", StringComparison.OrdinalIgnoreCase))
        {
            await HandleReportPeriodCommand(message);
            return;
        }
        if (text.StartsWith("/report_clients", StringComparison.OrdinalIgnoreCase))
        {
            await HandleReportClientsCommand(message);
            return;
        }

        switch (text)
        {
            case "🍽 Меню":
                await ShowCategories(chatId);
                break;
            case "🛒 Корзина":
                await ShowCart(chatId);
                break;
            default:
                await _botClient.SendMessage(
                    chatId,
                    "Я вас не понял. Используйте /start, чтобы открыть главное меню.");
                break;
        }
    }

    private async Task HandleHelpCommand(Message message)
    {
        var chatId = message.Chat.Id;
        var user = message.From!;
        var payload = message.Text?.Length > 5
            ? message.Text![5..].Trim()
            : string.Empty;

        if (_adminChatId.HasValue)
        {
            var userDisplayName = !string.IsNullOrEmpty(user.Username)
                ? "@" + user.Username
                : $"{user.FirstName} {user.LastName}".Trim();

            var adminText =
                "Новый запрос в поддержку\n" +
                $"От: {userDisplayName} (userId: {user.Id}, chatId: {chatId})\n" +
                (string.IsNullOrEmpty(payload) ? "" : $"Сообщение: {payload}");

            await _botClient.SendMessage(_adminChatId.Value, adminText);
        }

        await _botClient.SendMessage(
            chatId,
            "Ваш запрос передан в поддержку. Мы свяжемся с вами в ближайшее время.");
    }

    private async Task HandleAdminOrdersCommand(Message message)
    {
        var chatId = message.Chat.Id;

        if (!_adminChatId.HasValue || chatId != _adminChatId.Value)
        {
            await _botClient.SendMessage(chatId, "Эта команда доступна только администратору.");
            return;
        }

        var orders = await _db.Orders
            .Include(o => o.User)
            .OrderByDescending(o => o.CreatedAt)
            .Take(30)
            .ToListAsync();

        if (!orders.Any())
        {
            await _botClient.SendMessage(chatId, "Пока нет оформленных заказов.");
            return;
        }

        var lines = new List<string> { "Последние заказы:" };

        foreach (var order in orders)
        {
            var userName = order.User?.Name ?? "Неизвестно";
            lines.Add(
                $"Заказ №{order.Id} от {order.CreatedAt:dd.MM.yyyy HH:mm}\n" +
                $"Клиент: {userName}\n" +
                $"Адрес: {order.Address}, подъезд {order.Entrance}, кв. {order.Apartment}, домофон: {order.Intercom}\n" +
                $"Сумма: {order.TotalPrice} ₽, статус: {order.Status}\n");
        }

        var text = string.Join("\n", lines);

        // На случай очень длинного текста отправляем по частям
        const int chunkSize = 3500;
        for (int i = 0; i < text.Length; i += chunkSize)
        {
            var chunk = text.Substring(i, Math.Min(chunkSize, text.Length - i));
            await _botClient.SendMessage(chatId, chunk);
        }
    }

    private async Task HandleReportTodayCommand(Message message)
    {
        var chatId = message.Chat.Id;

        if (!_adminChatId.HasValue || chatId != _adminChatId.Value)
        {
            await _botClient.SendMessage(chatId, "Эта команда доступна только администратору.");
            return;
        }

        var now = DateTime.UtcNow;
        var from = now.Date;
        var to = from.AddDays(1);

        var text = await BuildOrdersReport(from, to, $"ОТЧЕТ ЗА {now:dd.MM.yyyy}");
        await _botClient.SendMessage(chatId, text);
    }

    private async Task HandleReportPeriodCommand(Message message)
    {
        var chatId = message.Chat.Id;

        if (!_adminChatId.HasValue || chatId != _adminChatId.Value)
        {
            await _botClient.SendMessage(chatId, "Эта команда доступна только администратору.");
            return;
        }

        var text = message.Text ?? string.Empty;
        var parts = text.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            await _botClient.SendMessage(chatId,
                "Неверный формат.\nИспользуйте: /report_period ДД.MM.ГГГГ-ДД.MM.ГГГГ");
            return;
        }

        var range = parts[1].Trim();
        var dates = range.Split('-', 2, StringSplitOptions.RemoveEmptyEntries);
        if (dates.Length != 2)
        {
            await _botClient.SendMessage(chatId,
                "Неверный формат диапазона.\nОжидается: ДД.MM.ГГГГ-ДД.MM.ГГГГ");
            return;
        }

        if (!DateTime.TryParseExact(dates[0].Trim(), "dd.MM.yyyy", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var fromDate) ||
            !DateTime.TryParseExact(dates[1].Trim(), "dd.MM.yyyy", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var toDate))
        {
            await _botClient.SendMessage(chatId,
                "Неверный формат дат. Используйте ДД.MM.ГГГГ-ДД.MM.ГГГГ");
            return;
        }

        if (toDate < fromDate)
        {
            await _botClient.SendMessage(chatId,
                "Дата окончания периода не может быть раньше даты начала.");
            return;
        }

        var from = fromDate.Date;
        var to = toDate.Date.AddDays(1);

        var title = $"ОТЧЕТ ЗА ПЕРИОД {fromDate:dd.MM.yyyy} - {toDate:dd.MM.yyyy}";
        var reportText = await BuildOrdersReport(from, to, title);
        await _botClient.SendMessage(chatId, reportText);
    }

    private async Task HandleReportClientsCommand(Message message)
    {
        var chatId = message.Chat.Id;

        if (!_adminChatId.HasValue || chatId != _adminChatId.Value)
        {
            await _botClient.SendMessage(chatId, "Эта команда доступна только администратору.");
            return;
        }

        var clients = await _db.Orders
            .Include(o => o.User)
            .GroupBy(o => o.UserId)
            .Select(g => new
            {
                UserId = g.Key,
                UserName = g.First().User.Name,
                OrdersCount = g.Count(),
                TotalSpent = g.Sum(o => o.TotalPrice)
            })
            .OrderByDescending(x => x.TotalSpent)
            .ThenByDescending(x => x.OrdersCount)
            .Take(20)
            .ToListAsync();

        if (!clients.Any())
        {
            await _botClient.SendMessage(chatId, "Пока нет клиентов с оформленными заказами.");
            return;
        }

        var lines = new List<string>
        {
            "👥 ОТЧЕТ ПО КЛИЕНТАМ",
            "━━━━━━━━━━━━━━━━━━━━━"
        };

        var index = 1;
        foreach (var c in clients)
        {
            lines.Add(
                $"{index}. {c.UserName} — {c.OrdersCount} заказ(ов), всего на {c.TotalSpent} ₽");
            index++;
        }

        var text = string.Join("\n", lines);
        await _botClient.SendMessage(chatId, text);
    }

    private async Task<string> BuildOrdersReport(DateTime fromUtc, DateTime toUtc, string title)
    {
        var ordersQuery = _db.Orders
            .Where(o => o.CreatedAt >= fromUtc && o.CreatedAt < toUtc);

        var orders = await ordersQuery.ToListAsync();

        if (!orders.Any())
        {
            return $"{title}\n\nЗа указанный период заказы отсутствуют.";
        }

        var totalOrders = orders.Count;
        var totalRevenue = orders.Sum(o => o.TotalPrice);

        var statusCounts = orders
            .GroupBy(o => o.Status)
            .ToDictionary(g => g.Key ?? "Не указан", g => g.Count());

        // Топ-3 блюд
        var topFoods = await _db.OrderItems
            .Where(oi => orders.Select(o => o.Id).Contains(oi.OrderId))
            .Include(oi => oi.Food)
            .GroupBy(oi => oi.Food.Name)
            .Select(g => new
            {
                FoodName = g.Key,
                Count = g.Sum(x => x.Quantity)
            })
            .OrderByDescending(x => x.Count)
            .Take(3)
            .ToListAsync();

        var lines = new List<string>
        {
            $"📊 {title}",
            "━━━━━━━━━━━━━━━━━━━━━",
            $"✅ Всего заказов: {totalOrders}",
            $"💰 Выручка: {totalRevenue} ₽",
            "",
            "📌 ПО СТАТУСАМ:"
        };

        foreach (var kvp in statusCounts)
        {
            lines.Add($"{kvp.Key}: {kvp.Value}");
        }

        lines.Add("");
        lines.Add("🔥 ТОП-3 БЛЮДА:");

        if (topFoods.Any())
        {
            var i = 1;
            foreach (var f in topFoods)
            {
                lines.Add($"{i}. {f.FoodName} — {f.Count} заказ(ов)");
                i++;
            }
        }
        else
        {
            lines.Add("Нет данных по блюдам за выбранный период.");
        }

        return string.Join("\n", lines);
    }

    private async Task HandleCallback(CallbackQuery callback)
    {
        var chatId = callback.Message!.Chat.Id;
        var data = callback.Data ?? string.Empty;

        if (data.StartsWith("cat:"))
        {
            var catStr = data.Substring("cat:".Length);
            if (Enum.TryParse<FoodCategory>(catStr, out var category))
            {
                await ShowFoodsByCategory(chatId, category);
            }
        }
        else if (data.StartsWith("add:"))
        {
            if (int.TryParse(data.Substring("add:".Length), out var foodId))
            {
                var food = await _db.Foods.FirstOrDefaultAsync(f => f.Id == foodId);
                if (food != null)
                {
                    AddToCart(chatId, food);
                    await _botClient.AnswerCallbackQuery(callback.Id, "Добавлено в корзину");
                }
            }

            await ShowCart(chatId);
        }
        else if (data == "checkout")
        {
            await StartCheckout(chatId);
        }
    }

    private async Task RegisterUserIfNeeded(Message message)
    {
        var telegramUser = message.From!;
        var chatId = message.Chat.Id;

        var existing = await _db.Users.FirstOrDefaultAsync(u => u.TelegramUserId == telegramUser.Id);
        if (existing != null)
        {
            existing.TelegramChatId = chatId;
            await _db.SaveChangesAsync();
            return;
        }

        var user = new database.Models.User
        {
            Name = string.IsNullOrEmpty(telegramUser.Username)
                ? $"{telegramUser.FirstName} {telegramUser.LastName}".Trim()
                : telegramUser.Username,
            TelegramUserId = telegramUser.Id,
            TelegramChatId = chatId
        };

        await _userService.Add(user);
    }

    private async Task ShowMainMenu(long chatId)
    {
        var keyboard = new ReplyKeyboardMarkup(new[]
        {
            new KeyboardButton[] { "🍽 Меню", "🛒 Корзина" }
        })
        {
            ResizeKeyboard = true
        };

        await _botClient.SendMessage(
            chatId,
            "Добро пожаловать в ресторан-бот! Выберите действие:",
            replyMarkup: keyboard);
    }

    private async Task ShowCategories(long chatId)
    {
        var keyboard = new InlineKeyboardMarkup(new[]
        {
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🥣 Супы", $"cat:{FoodCategory.Soup}"),
                InlineKeyboardButton.WithCallbackData("🍜 Воки", $"cat:{FoodCategory.Wok}")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🥗 Салаты", $"cat:{FoodCategory.Salad}"),
                InlineKeyboardButton.WithCallbackData("🍤 Закуски", $"cat:{FoodCategory.Snack}")
            }
        });

        await _botClient.SendMessage(
            chatId,
            "Выберите категорию блюд:",
            replyMarkup: keyboard);
    }

    private async Task ShowFoodsByCategory(long chatId, FoodCategory category)
    {
        var foods = await _db.Foods
            .Where(f => f.Category == category)
            .ToListAsync();

        if (!foods.Any())
        {
            await _botClient.SendMessage(chatId, "В этой категории пока нет блюд.");
            return;
        }

        foreach (var food in foods)
        {
            var text =
                $"{food.Name}\n" +
                $"Вес: {food.WeightGrams} г\n" +
                $"Цена: {food.Price} ₽\n" +
                (string.IsNullOrEmpty(food.Description) ? string.Empty : $"{food.Description}\n");

            var keyboard = new InlineKeyboardMarkup(
                InlineKeyboardButton.WithCallbackData("Добавить в корзину", $"add:{food.Id}")
            );

            await _botClient.SendMessage(chatId, text, replyMarkup: keyboard);
        }
    }

    private void AddToCart(long chatId, Food food)
    {
        if (!Carts.TryGetValue(chatId, out var list))
        {
            list = new List<(Food food, int quantity)>();
            Carts[chatId] = list;
        }

        var existing = list.FirstOrDefault(x => x.food.Id == food.Id);
        if (existing.food != null)
        {
            var index = list.FindIndex(x => x.food.Id == food.Id);
            list[index] = (existing.food, existing.quantity + 1);
        }
        else
        {
            list.Add((food, 1));
        }
    }

    private async Task ShowCart(long chatId)
    {
        if (!Carts.TryGetValue(chatId, out var list) || list.Count == 0)
        {
            await _botClient.SendMessage(chatId, "Ваша корзина пуста.");
            return;
        }

        decimal total = 0;
        var lines = new List<string> { "Ваша корзина:" };

        foreach (var item in list)
        {
            var lineTotal = item.food.Price * item.quantity;
            total += lineTotal;
            lines.Add($"{item.food.Name} x{item.quantity} = {lineTotal} ₽");
        }

        lines.Add($"Итого: {total} ₽");

        var keyboard = new InlineKeyboardMarkup(
            InlineKeyboardButton.WithCallbackData("💳 Оплатить / оформить заказ", "checkout")
        );

        await _botClient.SendMessage(chatId, string.Join("\n", lines), replyMarkup: keyboard);
    }

    private async Task StartCheckout(long chatId)
    {
        if (!Carts.TryGetValue(chatId, out var list) || list.Count == 0)
        {
            await _botClient.SendMessage(chatId, "Корзина пуста, добавьте блюда перед оформлением заказа.");
            return;
        }

        var draft = new OrderDraft
        {
            ChatId = chatId,
            Step = OrderDraftStep.WaitingAddress
        };
        OrderDrafts[chatId] = draft;

        await _botClient.SendMessage(chatId,
            "Пожалуйста, введите адрес доставки (улица, дом):");
    }

    private async Task HandleOrderDraftInput(Message message, OrderDraft draft)
    {
        var chatId = draft.ChatId;
        var text = message.Text ?? string.Empty;

        switch (draft.Step)
        {
            case OrderDraftStep.WaitingAddress:
                draft.Address = text;
                draft.Step = OrderDraftStep.WaitingEntrance;
                await _botClient.SendMessage(chatId, "Введите подъезд:");
                break;
            case OrderDraftStep.WaitingEntrance:
                draft.Entrance = text;
                draft.Step = OrderDraftStep.WaitingApartment;
                await _botClient.SendMessage(chatId, "Введите номер квартиры:");
                break;
            case OrderDraftStep.WaitingApartment:
                draft.Apartment = text;
                draft.Step = OrderDraftStep.WaitingIntercom;
                await _botClient.SendMessage(chatId, "Введите код домофона (или '-' если нет):");
                break;
            case OrderDraftStep.WaitingIntercom:
                draft.Intercom = text;
                draft.Step = OrderDraftStep.Completed;
                await FinalizeOrder(draft);
                break;
        }
    }

    private async Task FinalizeOrder(OrderDraft draft)
    {
        var chatId = draft.ChatId;

        if (!Carts.TryGetValue(chatId, out var cart) || cart.Count == 0)
        {
            await _botClient.SendMessage(chatId,
                "Корзина пуста, не удалось создать заказ.");
            return;
        }

        var user = await _db.Users.FirstOrDefaultAsync(u => u.TelegramChatId == chatId);
        if (user == null)
        {
            await _botClient.SendMessage(chatId,
                "Не найден пользователь. Отправьте /start для регистрации и попробуйте снова.");
            return;
        }

        decimal total = 0;
        var order = new Order
        {
            UserId = user.Id,
            Address = draft.Address!,
            Entrance = draft.Entrance!,
            Apartment = draft.Apartment!,
            Intercom = draft.Intercom ?? "-",
            Status = "New"
        };

        foreach (var item in cart)
        {
            var lineTotal = item.food.Price * item.quantity;
            total += lineTotal;

            order.Items.Add(new OrderItem
            {
                FoodId = item.food.Id,
                Quantity = item.quantity,
                UnitPrice = item.food.Price
            });
        }

        order.TotalPrice = total;

        _db.Orders.Add(order);
        await _db.SaveChangesAsync();

        // Очищаем корзину и черновик
        Carts.Remove(chatId);
        OrderDrafts.Remove(chatId);

        await _botClient.SendMessage(chatId,
            $"Заказ №{order.Id} оформлен!\n" +
            $"Адрес: {order.Address}, подъезд {order.Entrance}, кв. {order.Apartment}, домофон: {order.Intercom}\n" +
            $"Сумма к оплате: {order.TotalPrice} ₽.\n\n" +
            "Оплату можно произвести курьеру при доставке.");

        await ShowMainMenu(chatId);
    }

    private class OrderDraft
    {
        public long ChatId { get; set; }
        public OrderDraftStep Step { get; set; }
        public string? Address { get; set; }
        public string? Entrance { get; set; }
        public string? Apartment { get; set; }
        public string? Intercom { get; set; }
    }

    private enum OrderDraftStep
    {
        WaitingAddress,
        WaitingEntrance,
        WaitingApartment,
        WaitingIntercom,
        Completed
    }
}



