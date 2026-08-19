using System.ComponentModel;

namespace PMC_Wholesale_POS.Models
{
    public class BillDescription : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        public int BillItemId { get; set; }
        public int Id { get => BillItemId; set => BillItemId = value; }
        public string BillId { get; set; } = string.Empty;

        private string _itemName = string.Empty;
        public string ItemName
        {
            get => _itemName;
            set { _itemName = value; OnChanged(nameof(ItemName), nameof(ItemDescription), nameof(DisplayName)); }
        }

        public string ItemDescription { get => ItemName; set => ItemName = value; }

        private double _price;
        public double Price
        {
            get => _price;
            set { _price = value; OnChanged(nameof(Price), nameof(UnitPrice)); TotalPrice = _quantity * _price; }
        }

        public double UnitPrice { get => Price; set => Price = value; }

        private double _quantity;
        public double Quantity
        {
            get => _quantity;
            set { _quantity = value; OnChanged(nameof(Quantity)); TotalPrice = _quantity * _price; }
        }

        private double _totalPrice;
        public double TotalPrice
        {
            get => _totalPrice;
            set { _totalPrice = value; OnChanged(nameof(TotalPrice)); }
        }

        public double DiscountAmount { get; set; }
        public int ItemInternalId { get; set; }
        public string ItemId { get; set; } = string.Empty;
        public string? Barcode { get; set; }
        public string? NameUrdu { get; set; }
        public int? TypeId { get; set; }
        public string? TypeName { get; set; }
        public string Unit { get; set; } = "KG";

        public string DisplayName => ItemName;
        public string ReceiptEnglishName => ItemName;
        public string? ReceiptUrduName => NameUrdu;
        public string QuantityDisplay => $"{Quantity:0.###} {Unit}".Trim();
        public string ReceiptQuantityDisplay => Quantity.ToString("0.###");

        private void OnChanged(params string[] names)
        {
            foreach (var n in names)
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
        }
    }
}
