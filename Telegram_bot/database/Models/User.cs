namespace database.Models
{
    public class User
    {
        public int Id { get; set; }

        // Отображаемое имя пользователя (например, из Telegram username или first name)
        public string Name { get; set; } = string.Empty;

        // Идентификатор пользователя в Telegram (для связи заказов с телеграм-аккаунтом)
        public long TelegramUserId { get; set; }

        public long TelegramChatId { get; set; }

        // На будущее: роль (admin, user и т.д.)
        public string Role { get; set; } = "user";

        // В этом проекте пароль не используется, но оставляем поле, если понадобится веб-админка
        public string? Password { get; set; }

        public ICollection<Order> Orders { get; set; } = new List<Order>();
    }
}
 