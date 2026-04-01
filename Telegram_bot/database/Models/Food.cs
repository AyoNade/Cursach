using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace database.Models
{
    public enum FoodCategory
    {
        Soup = 1,     // Супы
        Wok = 2,      // Воки
        Salad = 3,    // Салаты
        Snack = 4     // Закуски
    }

    public class Food
    {
        public int Id { get; set; }

        // Название блюда
        public string Name { get; set; } = string.Empty;

        // Категория (супы, воки, салаты, закуски)
        public FoodCategory Category { get; set; }

        // Граммовка
        public int WeightGrams { get; set; }

        // Цена за блюдо
        public decimal Price { get; set; }

        // Описание (опционально)
        public string? Description { get; set; }

        public ICollection<OrderItem> OrderItems { get; set; } = new List<OrderItem>();
    }
}
