using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Receipts;

/// <summary>
/// Zwei ähnliche Artikel, die der Nutzer als „nicht doppelt“ markiert hat – „Mögliche Doppelte“ schlägt sie nicht wieder vor.
/// Die kleinere Id steht immer zuerst, damit jedes Paar nur einmal vorkommt.
/// </summary>
public class DismissedArticlePair : Entity
{
    public int FirstArticleId { get; private set; }
    public int SecondArticleId { get; private set; }

    public static DismissedArticlePair Create(int articleId, int otherArticleId)
    {
        if (articleId == otherArticleId)
        {
            throw new DomainException("Ein Artikel ist kein Paar mit sich selbst.");
        }
        return new DismissedArticlePair
        {
            FirstArticleId = Math.Min(articleId, otherArticleId),
            SecondArticleId = Math.Max(articleId, otherArticleId),
        };
    }

    public bool Is(int articleId, int otherArticleId) =>
        FirstArticleId == Math.Min(articleId, otherArticleId) && SecondArticleId == Math.Max(articleId, otherArticleId);
}
