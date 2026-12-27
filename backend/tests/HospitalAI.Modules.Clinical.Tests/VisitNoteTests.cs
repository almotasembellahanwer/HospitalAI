using HospitalAI.Modules.Clinical.Domain;

namespace HospitalAI.Modules.Clinical.Tests;

public class VisitNoteTests
{
    private static readonly DateTimeOffset Now = ClinicalHostFactory.Now;
    private static readonly SoapText Complete = new("S", "O", "A", "P");

    private static VisitNote NewVisit() => VisitNote.Create(Guid.NewGuid(), Guid.NewGuid(), "raw", Now);

    [Fact]
    public void A_new_note_is_an_unsigned_draft_without_ai()
    {
        var visit = NewVisit();

        Assert.Equal(VisitStatus.Draft, visit.Status);
        Assert.False(visit.AiDrafted);
        Assert.Null(visit.SignedAt);
    }

    [Theory]
    [InlineData("", "O", "A", "P")]
    [InlineData("S", " ", "A", "P")]
    [InlineData("S", "O", "", "P")]
    [InlineData("S", "O", "A", "\n")]
    public void Signing_needs_all_four_fields(string s, string o, string a, string p)
    {
        var visit = NewVisit();
        visit.Update("raw", new SoapText(s, o, a, p), null);

        Assert.Equal(VisitErrors.Incomplete, visit.Sign(Now).Error);
        Assert.Equal(VisitStatus.Draft, visit.Status);
    }

    [Fact]
    public void A_signed_note_cannot_be_changed_or_signed_again()
    {
        var visit = NewVisit();
        visit.Update("raw", Complete, null);

        Assert.True(visit.Sign(Now).IsSuccess);
        Assert.Equal(Now, visit.SignedAt);
        Assert.Equal(VisitErrors.AlreadySigned, visit.Sign(Now.AddDays(1)).Error);
        Assert.Equal(VisitErrors.AlreadySigned, visit.Update("changed", Complete, null).Error);
        Assert.Equal("raw", visit.RawNotes);
        Assert.Equal(Now, visit.SignedAt);
    }

    [Fact]
    public void The_ai_mark_survives_later_manual_edits()
    {
        var visit = NewVisit();
        visit.Update("raw", Complete, "model-a");
        visit.Update("raw", Complete with { Plan = "edited" }, null);

        Assert.True(visit.AiDrafted);
        Assert.Equal("model-a", visit.AiModel);
    }
}
