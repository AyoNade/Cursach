using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace database.Models
{
    public class Order
    {
        public int Id { get; set; }

        public int UserId { get; set; }
        public User User { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        // Адрес доставки
        public string Address { get; set; }
        public string Entrance { get; set; }      // Подъезд
        public string Apartment { get; set; }     // Номер квартиры
        public string Intercom { get; set; }      // Домофон

        // Статус заказа (в упрощённом виде строкой)
        public string Status { get; set; } = "PendingPayment";

        public ICollection<OrderItem> Items { get; set; } = new List<OrderItem>();

        public decimal TotalPrice { get; set; }
    }
}
