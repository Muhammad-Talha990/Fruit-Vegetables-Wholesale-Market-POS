namespace PMC_Wholesale_POS.Models
{
    /// <summary>Legacy UI shim — fixed unit prices removed; price entered per bill line.</summary>
    public class ItemType
    {
        public int TypeId { get; set; }
        public int ItemId { get; set; }
        public string TypeName { get; set; } = "Default";
        public double Price { get; set; }
        public string? Note { get; set; }
        public int SortOrder { get; set; } = 1;
        public bool IsActive { get; set; } = true;
        public bool HasNote => !string.IsNullOrWhiteSpace(Note);
    }
}
