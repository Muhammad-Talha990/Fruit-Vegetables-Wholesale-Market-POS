using Microsoft.Data.Sqlite;

namespace PMC_Wholesale_POS.Data
{
    /// <summary>
    /// Built-in fruit/vegetable catalog shipped with the installer.
    /// Existing user items are never overwritten (INSERT OR IGNORE by name).
    /// </summary>
    internal static class CatalogSeed
    {
        public static void Seed(SqliteConnection conn)
        {
            foreach (var (name, urdu, category, image) in Items)
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    INSERT OR IGNORE INTO Items (Item_Name, NameUrdu, CategoryId, ImagePath, IsActive)
                    SELECT @name, @urdu, CategoryId, @img, 1
                    FROM Categories
                    WHERE Name = @cat;";
                cmd.Parameters.AddWithValue("@name", name);
                cmd.Parameters.AddWithValue("@urdu", string.IsNullOrWhiteSpace(urdu) ? (object)System.DBNull.Value : urdu);
                cmd.Parameters.AddWithValue("@cat", category);
                cmd.Parameters.AddWithValue("@img", string.IsNullOrWhiteSpace(image) ? (object)System.DBNull.Value : image);
                cmd.ExecuteNonQuery();
            }
        }

        private static readonly (string Name, string Urdu, string Category, string Image)[] Items =
        {
            ("Apple", "سیب", "Fruits", "Assets/Products/apple.png"),
            ("Apple gourd", "ٹینڈا", "Vegetables", "Assets/Products/apple gourd.jpg"),
            ("Apricot", "خوبانی", "Fruits", "Assets/Products/Appricot.jpeg"),
            ("Avocado", "ایوکاڈو", "Fruits", "Assets/Products/avocado.png"),
            ("Banana", "کیلا", "Fruits", "Assets/Products/banana.png"),
            ("Beetroot", "چقندر", "Vegetables", "Assets/Products/beetroot.png"),
            ("Bitter gourd", "کریلا", "Vegetables", "Assets/Products/bitter gourd.png"),
            ("Black currant", "فالسہ", "Fruits", "Assets/Products/Black Currant.png"),
            ("Bottle gourd", "لوکی", "Vegetables", "Assets/Products/bottle gourd.png"),
            ("Broccoli", "بروکلی", "Vegetables", "Assets/Products/broccoli.png"),
            ("Cabbage", "بند گوبھی", "Vegetables", "Assets/Products/cabbage.png"),
            ("Capsicum", "شملہ مرچ", "Vegetables", "Assets/Products/capsicum.png"),
            ("Carrot", "گاجر", "Vegetables", "Assets/Products/carrot.png"),
            ("Cauliflower", "پھول گوبھی", "Vegetables", "Assets/Products/cauli flower.png"),
            ("Cherry", "چیری", "Fruits", "Assets/Products/cherry.png"),
            ("Cluster beans", "گوار پھلی", "Vegetables", "Assets/Products/Cluster Beans.png"),
            ("Coconut", "ناریل", "Fruits", "Assets/Products/Coconut.jpeg"),
            ("Coriander", "دھنیا", "Vegetables", "Assets/Products/coriander.png"),
            ("Corn", "مکئی", "Vegetables", "Assets/Products/corn.png"),
            ("Cucumber", "کھیرا", "Vegetables", "Assets/Products/cocumber.png"),
            ("Date", "کھجور", "Fruits", "Assets/Products/Dates.jpeg"),
            ("Eggplant", "بینگن", "Vegetables", "Assets/Products/eggplant.png"),
            ("Fenugreek", "میتھی", "Vegetables", "Assets/Products/Fenugreek.png"),
            ("Galia melon", "سردا", "Fruits", "Assets/Products/Melon.jpeg"),
            ("Garlic", "لہسن", "Vegetables", "Assets/Products/garlic.png"),
            ("Ginger", "ادرک", "Vegetables", "Assets/Products/ginger.png"),
            ("Grapefruit", "چکوترا", "Fruits", "Assets/Products/grapefruit.png"),
            ("Grapes", "انگور", "Fruits", "Assets/Products/grape.png"),
            ("Green Mango", "املی", "Fruits", "Assets/Products/Green mango.png"),
            ("Green chili", "ہری مرچ", "Vegetables", "Assets/Products/chillie.png"),
            ("Guava", "امرود", "Fruits", "Assets/Products/guava.png"),
            ("Java Plum", "جامن", "Fruits", "Assets/Products/java plum.png"),
            ("Kiwi", "کیوی", "Fruits", "Assets/Products/Kiwi.jpg"),
            ("Lemon", "لیموں", "Vegetables", "Assets/Products/lemon.png"),
            ("Lettuce", "سلاد پتا", "Vegetables", "Assets/Products/lettuce.png"),
            ("Lime", "میٹھا", "Fruits", "Assets/Products/Lime.png"),
            ("Loquat", "لوکاٹ", "Fruits", "Assets/Products/Loquat.png"),
            ("Lychee", "لیچی", "Fruits", "Assets/Products/lychee.png"),
            ("Mango", "آم", "Fruits", "Assets/Products/mango.png"),
            ("Melon", "خربوزہ", "Fruits", "Assets/Products/Melon.jpeg"),
            ("Mint", "پودینہ", "Vegetables", "Assets/Products/mint.png"),
            ("Moringa", "سہانجنا", "Vegetables", "Assets/Products/Moringa.png"),
            ("Mulberry", "شہتوت", "Fruits", "Assets/Products/mulberry.png"),
            ("Musk melon", "گرما", "Fruits", "Assets/Products/Melon.jpeg"),
            ("Mustard greens", "سرسوں کا ساگ", "Vegetables", "Assets/Products/Mustard Green.png"),
            ("Okra", "بھنڈی", "Vegetables", "Assets/Products/Okra.png"),
            ("Onion", "پیاز", "Vegetables", "Assets/Products/onion.png"),
            ("Orange", "مالٹا", "Fruits", "Assets/Products/orange.png"),
            ("Orchid Tree", "کچنار", "Vegetables", "Assets/Products/Orchid Tree.png"),
            ("Papaya", "پپیتا", "Fruits", "Assets/Products/Papaya.jpeg"),
            ("Peach", "آڑو", "Fruits", "Assets/Products/peach.png"),
            ("Pear", "ناشپاتی", "Fruits", "Assets/Products/pear.png"),
            ("Persimmon", "املوک", "Fruits", "Assets/Products/Persimmon.png"),
            ("Pineapple", "انناس", "Fruits", "Assets/Products/Pineapple.jpeg"),
            ("Plum", "آلو بخارا", "Fruits", "Assets/Products/Plum.jpeg"),
            ("Pomegranate", "انار", "Fruits", "Assets/Products/pomegranate.png"),
            ("Potato", "آلو", "Vegetables", "Assets/Products/potato.png"),
            ("Pumpkin", "کدو", "Vegetables", "Assets/Products/Pumpkin.png"),
            ("Radish", "مولی", "Vegetables", "Assets/Products/radish.png"),
            ("Red cabbage", "لال بند گوبھی", "Vegetables", "Assets/Products/Red Cabbage.png"),
            ("Ridge gourd", "توری", "Vegetables", "Assets/Products/RidgeGourd.jpg"),
            ("Sapodilla", "چیکو", "Fruits", "Assets/Products/sapodilla.png"),
            ("Spinach", "پالک", "Vegetables", "Assets/Products/spinach.png"),
            ("Spring onion", "ہرا پیاز", "Vegetables", "Assets/Products/onion.png"),
            ("Strawberry", "اسٹرابیری", "Fruits", "Assets/Products/strawberry.png"),
            ("Sugarcane", "گنا", "Fruits", "Assets/Products/Sugarcane.png"),
            ("Sweet lime", "مسمی", "Fruits", "Assets/Products/Sweet Lime.png"),
            ("Sweet potato", "شکر قندی", "Vegetables", "Assets/Products/Sweet Potato.jpeg"),
            ("Tamarind", "املی", "Vegetables", "Assets/Products/tamarind.png"),
            ("Taro root", "اروی", "Vegetables", "Assets/Products/Taro root.png"),
            ("Tinda", "ٹنڈا", "Vegetables", "Assets/Products/Tinda.jpg"),
            ("Tomato", "ٹماٹر", "Vegetables", "Assets/Products/tomato.png"),
            ("Turnip", "شلجم", "Vegetables", "Assets/Products/turnip.png"),
            ("Water chestnut", "سنگاڑا", "Fruits", "Assets/Products/Water Chestnut.png"),
            ("Watermelon", "تربوز", "Fruits", "Assets/Products/watermelon.png"),
        };
    }
}
