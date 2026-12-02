using ErgApp.Server.Application.Push;
using ErgApp.Server.Domain.Inbox;

namespace ErgApp.Server.Tests.Push;

public sealed class PushTextsTests
{
    private static readonly Guid s_result = Guid.Parse("6a1f5f55-8a8e-4a50-9d0c-6c2a7f0f0b11");

    [Theory]
    [InlineData(true, "es", "Tu resultado de «Fran» está aprobado")]
    [InlineData(false, "es", "Tu resultado de «Fran» no se ha aprobado")]
    [InlineData(true, "fr-FR", "Ton résultat de «Fran» est approuvé")]
    [InlineData(false, "de", "Tu resultado de «Fran» no se ha aprobado")]
    public void AReviewedResult_SaysWhetherItWasApproved_InThePhonesLanguage(bool approved, string language, string expected)
    {
        PushMessage message = PushTexts.Write(new NoticePush(Guid.NewGuid(), NoticeKind.ResultReviewed, s_result, "Fran", approved), language, "Thre3ways");

        Assert.Equal(("Thre3ways", expected), (message.Title, message.Body));
    }

    [Fact]
    public void EveryKind_HasALineInEveryLanguage_AndATagSoTheNewestReplacesTheOlder()
    {
        foreach (NoticeKind kind in Enum.GetValues<NoticeKind>())
        {
            foreach (string language in new[] { "es", "ca", "en", "fr" })
            {
                PushMessage message = PushTexts.Write(new NoticePush(Guid.NewGuid(), kind, s_result, null, null), language, "Thre3ways");

                Assert.False(string.IsNullOrWhiteSpace(message.Body));
                Assert.DoesNotContain("{0}", message.Body, StringComparison.Ordinal);
                Assert.Equal($"{(int)kind}:{s_result:N}", message.Tag);
                Assert.Equal(((int)kind).ToString(System.Globalization.CultureInfo.InvariantCulture), message.Data["kind"]);
            }
        }
    }
}
