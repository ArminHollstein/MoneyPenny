using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.Domain.Tests;

public class CategoryTaxRelevanceTests
{
    private static readonly CategoryClassifier Classifier = new(new CategoryHierarchy(
    [
        new Category { Id = 1, Name = "Haushalt", IsTaxRelevant = true },
        new Category { Id = 2, Name = "Handwerker", ParentId = 1 },
        new Category { Id = 3, Name = "Lebensmittel" },
    ]));

    [Fact]
    public void IsTaxRelevant_IsInheritedFromParent()
    {
        Assert.True(Classifier.IsTaxRelevant(1));
        Assert.True(Classifier.IsTaxRelevant(2));
    }

    [Fact]
    public void IsTaxRelevant_IsFalseForOtherOrMissingCategories()
    {
        Assert.False(Classifier.IsTaxRelevant(3));
        Assert.False(Classifier.IsTaxRelevant(null));
    }
}
