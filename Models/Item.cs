using System.Collections.Generic;

namespace PMC_Wholesale_POS.Models
{
    public class Item
    {
        public int ItemId { get; set; }
        public int Id { get => ItemId; set => ItemId = value; }

        public string ItemName { get; set; } = string.Empty;
        public string Description { get => ItemName; set => ItemName = value; }

        public string? NameUrdu { get; set; }
        public string? Barcode { get; set; }
        public int? CategoryId { get; set; }
        public string? CategoryName { get; set; }
        public string? ItemCategory { get => CategoryName; set => CategoryName = value; }

        public string? ImagePath { get; set; }
        public bool IsActive { get; set; } = true;
        public System.DateTime? UpdatedAt { get; set; }

        public string DisplayName =>
            !string.IsNullOrWhiteSpace(NameUrdu) ? $"{ItemName} ({NameUrdu})" : ItemName;

        public string PosCode =>
            !string.IsNullOrWhiteSpace(Barcode) ? Barcode.Trim() : ItemId.ToString();

        public string DisplayLabel => DisplayName;

        public List<ItemType> Types { get; set; } = new();
    }
}
