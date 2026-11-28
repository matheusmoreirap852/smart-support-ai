using FluentAssertions;
using SmartSupport.Domain.Common;
using SmartSupport.Domain.Tickets;

namespace SmartSupport.UnitTests.Domain;

public class TicketTests
{
    private static Ticket NewTicket() => Ticket.Open("Erro no login", "Não consigo acessar a conta", "Cliente@Empresa.com");

    [Fact]
    public void Open_ShouldCreateOpenTicket_AndRaiseTicketCreated()
    {
        var ticket = NewTicket();

        ticket.Status.Should().Be(TicketStatus.Open);
        ticket.Category.Should().Be(TicketCategory.Uncategorized);
        ticket.CustomerEmail.Value.Should().Be("cliente@empresa.com");
        ticket.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<TicketCreated>();
    }

    [Theory]
    [InlineData("", "descrição", "a@b.com")]
    [InlineData("título", " ", "a@b.com")]
    [InlineData("título", "descrição", "email-invalido")]
    public void Open_WithInvalidData_ShouldThrowDomainException(string title, string description, string email)
    {
        var act = () => Ticket.Open(title, description, email);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Open_WithTooLongTitle_ShouldThrow()
    {
        var act = () => Ticket.Open(new string('x', Ticket.MaxTitleLength + 1), "d", "a@b.com");

        act.Should().Throw<DomainException>().WithMessage("*máximo*");
    }

    [Fact]
    public void Triage_ShouldUpdateClassification_AndRaiseEvent()
    {
        var ticket = NewTicket();
        ticket.ClearDomainEvents();

        ticket.Triage(TicketCategory.Account, TicketPriority.High, 0.9, "Tente redefinir a senha.");

        ticket.Status.Should().Be(TicketStatus.Triaged);
        ticket.Priority.Should().Be(TicketPriority.High);
        ticket.Version.Should().Be(1);
        ticket.RequiresHumanReview.Should().BeFalse();
        ticket.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<TicketTriaged>();
    }

    [Theory]
    [InlineData(0.5, TicketPriority.Low, true)]
    [InlineData(0.95, TicketPriority.Critical, true)]
    [InlineData(0.95, TicketPriority.Medium, false)]
    public void RequiresHumanReview_ShouldFollowConfidenceAndPriorityRule(double confidence, TicketPriority priority, bool expected)
    {
        var ticket = NewTicket();

        ticket.Triage(TicketCategory.Technical, priority, confidence);

        ticket.RequiresHumanReview.Should().Be(expected);
    }

    [Fact]
    public void Triage_WithConfidenceOutOfRange_ShouldThrow()
    {
        var act = () => NewTicket().Triage(TicketCategory.Billing, TicketPriority.Low, 1.5);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Resolve_ThenClose_ShouldFollowLifecycle()
    {
        var ticket = NewTicket();

        ticket.Resolve("Senha redefinida.");
        ticket.Close();

        ticket.Status.Should().Be(TicketStatus.Closed);
        ticket.DomainEvents.Should().Contain(e => e is TicketResolved);
    }

    [Fact]
    public void Triage_AfterResolved_ShouldThrow()
    {
        var ticket = NewTicket();
        ticket.Resolve("ok");

        var act = () => ticket.Triage(TicketCategory.Other, TicketPriority.Low, 0.8);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Close_WhenNotResolved_ShouldThrow()
    {
        var act = () => NewTicket().Close();

        act.Should().Throw<DomainException>();
    }
}
