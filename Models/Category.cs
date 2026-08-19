namespace PMC_Wholesale_POS.Models
{
        /// <summary>Fixed product categories: Fruits and Vegetables only.</summary>
    public class Category
    {
        public int CategoryId { get; set; }
        public int DisplayOrder { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? NameUrdu { get; set; }
        public string DisplayLabel =>
            string.IsNullOrWhiteSpace(NameUrdu) ? Name : $"{Name} · {NameUrdu}";
        public string ChipLabel => DisplayLabel;
        public bool IsActive { get; set; } = true;
    }
}
