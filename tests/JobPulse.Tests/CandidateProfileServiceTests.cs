using JobPulse.Api.Data;
using JobPulse.Api.Models;
using JobPulse.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobPulse.Tests;

public class CandidateProfileServiceTests
{
    private sealed class CountingProfileExtractor : IProfileExtractor
    {
        public int CallCount { get; private set; }
        public Func<string, ExtractedProfile> Responder { get; set; } = _ => new ExtractedProfile(
            Summary: "Mid-level C# / .NET backend engineer.",
            TargetRoles: ["Backend Engineer"],
            TargetSeniority: "Mid-level",
            PreferredLocations: "Remote Germany",
            Languages: "English",
            Keywords: ["C#", ".NET", "PostgreSQL"],
            ExcludeKeywords: ["Junior", "Werkstudent"]);

        public Task<ExtractedProfile> ExtractFromCvTextAsync(string cvText, CancellationToken cancellationToken = default)
        {
            CallCount++;
            return Task.FromResult(Responder(cvText));
        }
    }

    private static JobPulseDbContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<JobPulseDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new JobPulseDbContext(options);
    }

    [Fact]
    public async Task ExtractAndSaveFromCvTextAsync_SameCvTwice_SkipsExtractorOnSecondCall()
    {
        await using var db = CreateInMemoryDb();
        var extractor = new CountingProfileExtractor();
        var service = new CandidateProfileService(db, extractor, NullLogger<CandidateProfileService>.Instance);

        var first = await service.ExtractAndSaveFromCvTextAsync("Daniel CV\nC# .NET PostgreSQL");
        var second = await service.ExtractAndSaveFromCvTextAsync("Daniel CV\nC# .NET PostgreSQL");

        Assert.False(first.FromCache);
        Assert.True(second.FromCache);
        Assert.Equal(1, extractor.CallCount);
        Assert.Equal(first.Profile.CvHash, second.Profile.CvHash);
        Assert.Equal(64, first.Profile.CvHash!.Length);
    }

    [Fact]
    public async Task ExtractAndSaveFromCvTextAsync_DifferentLineEndingsAndWhitespace_HitsCache()
    {
        await using var db = CreateInMemoryDb();
        var extractor = new CountingProfileExtractor();
        var service = new CandidateProfileService(db, extractor, NullLogger<CandidateProfileService>.Instance);

        var windowsText = "  Line 1\r\nLine 2\r\nC# .NET  ";
        var linuxText = "Line 1\nLine 2\nC# .NET";

        var first = await service.ExtractAndSaveFromCvTextAsync(windowsText);
        var second = await service.ExtractAndSaveFromCvTextAsync(linuxText);

        Assert.False(first.FromCache);
        Assert.True(second.FromCache);
        Assert.Equal(1, extractor.CallCount);
    }

    [Fact]
    public async Task ExtractAndSaveFromCvTextAsync_ForceTrue_CallsExtractorEvenWhenHashMatches()
    {
        await using var db = CreateInMemoryDb();
        var extractor = new CountingProfileExtractor();
        var service = new CandidateProfileService(db, extractor, NullLogger<CandidateProfileService>.Instance);

        var first = await service.ExtractAndSaveFromCvTextAsync("Same CV text");
        var forced = await service.ExtractAndSaveFromCvTextAsync("Same CV text", force: true);

        Assert.False(first.FromCache);
        Assert.False(forced.FromCache);
        Assert.Equal(2, extractor.CallCount);
    }

    [Fact]
    public async Task ExtractAndSaveFromCvTextAsync_DifferentCvText_UpdatesProfileAndHash()
    {
        await using var db = CreateInMemoryDb();
        var extractor = new CountingProfileExtractor();
        var service = new CandidateProfileService(db, extractor, NullLogger<CandidateProfileService>.Instance);

        var first = await service.ExtractAndSaveFromCvTextAsync("CV version 1");
        var firstHash = first.Profile.CvHash;
        var second = await service.ExtractAndSaveFromCvTextAsync("CV version 2 with Kubernetes");

        Assert.False(second.FromCache);
        Assert.Equal(2, extractor.CallCount);
        Assert.NotEqual(firstHash, second.Profile.CvHash);
    }

    [Fact]
    public async Task UpsertManualAsync_PreservesCvHash_SoSameCvReuploadDoesNotOverwriteManualEdits()
    {
        await using var db = CreateInMemoryDb();
        var extractor = new CountingProfileExtractor();
        var service = new CandidateProfileService(db, extractor, NullLogger<CandidateProfileService>.Instance);

        var initial = await service.ExtractAndSaveFromCvTextAsync("Original CV");

        var edited = await service.UpsertManualAsync(new CandidateProfileUpdateDto(
            Summary: "Manually tweaked summary",
            TargetRoles: ["Backend Engineer", "Platform Engineer"],
            TargetSeniority: "Mid-level",
            PreferredLocations: "Remote Germany",
            Languages: "English",
            Keywords: ["C#", ".NET", "Docker"],
            ExcludeKeywords: ["Junior"]));

        Assert.Equal(initial.Profile.CvHash, edited.CvHash);

        var reupload = await service.ExtractAndSaveFromCvTextAsync("Original CV");
        Assert.True(reupload.FromCache);
        Assert.Equal("Manually tweaked summary", reupload.Profile.Summary);
        Assert.Equal(1, extractor.CallCount);
    }
}
