using JobAggregator.Application.DTOs;
using JobAggregator.Application.Scraping.Processing;

namespace JobAggregator.UnitTests.Catalog;

public class FacebookContentHashTests
{
    private static FacebookRawPost Post(string text, params string[] images) => new() { Text = text, ImageUrls = images.ToList() };

    [Fact]
    public void Whitespace_differences_do_not_change_the_hash() =>
        Assert.Equal(FacebookContentHash.Compute(Post("Tuyển  phục vụ\n ca tối ")), FacebookContentHash.Compute(Post("Tuyển phục vụ ca tối")));

    [Fact]
    public void Unicode_composition_does_not_change_the_hash()
    {
        var composed = "Tuyển kế toán".Normalize(System.Text.NormalizationForm.FormC);
        var decomposed = "Tuyển kế toán".Normalize(System.Text.NormalizationForm.FormD);

        Assert.Equal(FacebookContentHash.Compute(Post(composed)), FacebookContentHash.Compute(Post(decomposed)));
    }

    [Fact]
    public void Expiring_cdn_tokens_and_image_order_do_not_change_the_hash() =>
        Assert.Equal(
            FacebookContentHash.Compute(Post("x", "https://scontent.fbcdn.net/a.jpg?oh=1&oe=2", "https://scontent.fbcdn.net/b.jpg?oh=1")),
            FacebookContentHash.Compute(Post("x", "https://scontent.fbcdn.net/b.jpg?oh=9", "https://scontent.fbcdn.net/a.jpg?oh=8&oe=7")));

    [Fact]
    public void Changed_text_or_images_change_the_hash()
    {
        var original = FacebookContentHash.Compute(Post("Tuyển phục vụ", "https://scontent.fbcdn.net/a.jpg"));

        Assert.NotEqual(original, FacebookContentHash.Compute(Post("Tuyển pha chế", "https://scontent.fbcdn.net/a.jpg")));
        Assert.NotEqual(original, FacebookContentHash.Compute(Post("Tuyển phục vụ", "https://scontent.fbcdn.net/b.jpg")));
    }

    [Fact]
    public void A_new_extraction_version_changes_the_hash_so_posts_are_extracted_again() =>
        Assert.NotEqual(FacebookContentHash.Compute(Post("x"), "v1"), FacebookContentHash.Compute(Post("x"), "v2"));
}
