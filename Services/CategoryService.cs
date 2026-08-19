using System;
using System.Collections.Generic;
using System.Linq;
using PMC_Wholesale_POS.Data.Repositories;
using PMC_Wholesale_POS.Models;

namespace PMC_Wholesale_POS.Services
{
    public class CategoryService
    {
        private static readonly string[] StaticCategoryNames = { "Fruits", "Vegetables" };

        private readonly CategoryRepository _repo;

        public CategoryService(CategoryRepository repo)
        {
            _repo = repo;
        }

        public List<Category> GetAll() => GetAllActive();

        /// <summary>Only Fruits and Vegetables — fixed catalog categories.</summary>
        public List<Category> GetAllActive()
        {
            return _repo.GetAllActive()
                .Where(c => StaticCategoryNames.Contains(c.Name, StringComparer.OrdinalIgnoreCase))
                .OrderBy(c => c.DisplayOrder)
                .ThenBy(c => c.Name)
                .ToList();
        }
    }
}
