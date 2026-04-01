using database;
using database.Models;
using Microsoft.EntityFrameworkCore;
using Services.Interfaces;
using Services.Services;
using Telegram.Bot;
using Telegram_bot.Services;

var builder = WebApplication.CreateBuilder(args);

// DbContext
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
builder.Services.AddDbContext<Appdatabase>(options =>
    options.UseNpgsql(connectionString));

// Application services
builder.Services.AddScoped<IUserService, UserService>();

// Telegram Bot
var botToken = builder.Configuration["TelegramBot:Token"];

if (string.IsNullOrWhiteSpace(botToken))
{
    throw new InvalidOperationException(
        "Telegram bot token is not configured. " +
        "Укажите TelegramBot:Token в appsettings.json или appsettings.Development.json.");
}

builder.Services.AddHttpClient("tgwebhook")
    .AddTypedClient<ITelegramBotClient>((httpClient, sp) =>
    {
        return new TelegramBotClient(botToken, httpClient);
    });

// Общий обработчик (scoped, т.к. использует DbContext) и long-polling сервис
builder.Services.AddScoped<BotUpdateHandler>();
builder.Services.AddHostedService<TelegramBotPollingService>();

var app = builder.Build();

// Инициализация БД и заполнение меню, если оно ещё пустое
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var db = services.GetRequiredService<Appdatabase>();
    db.Database.Migrate();

    if (!db.Foods.Any())
    {
        db.Foods.AddRange(
            // Супы
            new Food
            {
                Name = "Том Ям с креветкой",
                Category = FoodCategory.Soup,
                WeightGrams = 400,
                Price = 550,
                Description = "Классический острый суп Том Ям на кокосовом молоке с тигровой креветкой и шампиньонами."
            },
            new Food
            {
                Name = "Том Кха с курицей",
                Category = FoodCategory.Soup,
                WeightGrams = 400,
                Price = 520,
                Description = "Нежный кокосовый суп Том Кха с курицей, галангалом и лаймом."
            },
            new Food
            {
                Name = "Пряный суп с говядиной",
                Category = FoodCategory.Soup,
                WeightGrams = 420,
                Price = 590,
                Description = "Пряный бульон на основе Том Ям с ломтиками мраморной говядины."
            },

            // Воки
            new Food
            {
                Name = "Пад Тай с креветкой",
                Category = FoodCategory.Wok,
                WeightGrams = 450,
                Price = 630,
                Description = "Рисовая лапша Пад Тай с тигровой креветкой, арахисом и тамариндовым соусом."
            },
            new Food
            {
                Name = "Удон с говядиной в соусе Том Ям",
                Category = FoodCategory.Wok,
                WeightGrams = 450,
                Price = 650,
                Description = "Пшеничная лапша удон с говядиной, овощами и фирменным соусом Том Ям."
            },
            new Food
            {
                Name = "Жасминовый рис с курицей Том Ям",
                Category = FoodCategory.Wok,
                WeightGrams = 430,
                Price = 540,
                Description = "Обжаренный жасминовый рис с курицей и острым соусом Том Ям."
            },

            // Салаты
            new Food
            {
                Name = "Салат с манго и креветкой",
                Category = FoodCategory.Salad,
                WeightGrams = 250,
                Price = 520,
                Description = "Лёгкий салат с свежим манго, тигровой креветкой и лаймовым соусом."
            },
            new Food
            {
                Name = "Тайский салат с говядиной",
                Category = FoodCategory.Salad,
                WeightGrams = 260,
                Price = 560,
                Description = "Пикантный говяжий салат с овощами, кинзой и соусом на основе рыбного соуса."
            },
            new Food
            {
                Name = "ТомЯмбар Боул",
                Category = FoodCategory.Salad,
                WeightGrams = 300,
                Price = 580,
                Description = "Боул с рисом, овощами, соусом Том Ям и обжаренной курицей."
            },

            // Закуски
            new Food
            {
                Name = "Спринг-роллы с овощами",
                Category = FoodCategory.Snack,
                WeightGrams = 180,
                Price = 390,
                Description = "Хрустящие спринг-роллы с овощами и соусом чили."
            },
            new Food
            {
                Name = "Креветки темпура",
                Category = FoodCategory.Snack,
                WeightGrams = 200,
                Price = 620,
                Description = "Тигровые креветки в хрустящем кляре темпура с соусом спайси."
            },
            new Food
            {
                Name = "Крылья в азиатском соусе",
                Category = FoodCategory.Snack,
                WeightGrams = 260,
                Price = 490,
                Description = "Куриные крылья в сладко-остром азиатском соусе."
            }
        );

        db.SaveChanges();
    }
}

app.Run();
