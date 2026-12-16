using FluentAssertions;
using SmartSupport.Domain.Common;
using SmartSupport.Domain.Jobs;

namespace SmartSupport.UnitTests.Domain;

public class JobOpportunityTests
{
    private static JobOpportunity NewOpportunity() =>
        JobOpportunity.Create("user-1", "Empresa", "Desenvolvedor .NET", "Vaga sênior remota.", null, null, WorkplaceType.Remote);

    [Fact]
    public void Create_ShouldSetDefaultsAndTrimInput()
    {
        var opportunity = JobOpportunity.Create(
            " user-1 ", " Empresa ", " Senior .NET ", " Descrição ", "https://example.test/jobs/1",
            " Remoto ", WorkplaceType.Remote);

        opportunity.OwnerId.Should().Be("user-1");
        opportunity.Company.Should().Be("Empresa");
        opportunity.Role.Should().Be("Senior .NET");
        opportunity.VacancyStatus.Should().Be(VacancyStatus.Open);
        opportunity.ApplicationStage.Should().Be(ApplicationStage.Interested);
    }

    [Theory]
    [InlineData("", "Empresa", "Cargo", "Descrição", null)]
    [InlineData("user-1", "", "Cargo", "Descrição", null)]
    [InlineData("user-1", "Empresa", "", "Descrição", null)]
    [InlineData("user-1", "Empresa", "Cargo", "", null)]
    [InlineData("user-1", "Empresa", "Cargo", "Descrição", "javascript:alert(1)")]
    public void Create_WithInvalidData_ShouldThrow(
        string ownerId,
        string company,
        string role,
        string description,
        string? sourceUrl)
    {
        var act = () => JobOpportunity.Create(
            ownerId, company, role, description, sourceUrl, null, WorkplaceType.Remote);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void UpdateApplication_ShouldStoreStageResumeAndNotes()
    {
        var opportunity = NewOpportunity();

        opportunity.UpdateApplication(ApplicationStage.Applied, "Senior .NET v2", "Candidatura enviada.");

        opportunity.ApplicationStage.Should().Be(ApplicationStage.Applied);
        opportunity.ResumeVersion.Should().Be("Senior .NET v2");
        opportunity.Notes.Should().Be("Candidatura enviada.");
        opportunity.UpdatedAt.Should().NotBeNull();
    }
}
