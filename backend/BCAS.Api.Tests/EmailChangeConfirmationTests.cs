using System.Reflection;
using BCAS.Api.Data;
using BCAS.Api.Exceptions;
using BCAS.Api.Services;
using Microsoft.Extensions.Caching.Memory;
using Xunit;

namespace BCAS.Api.Tests;

public class EmailChangeConfirmationTests
{
    private sealed class Mail : IEmailSender
    {
        public List<(string To, string Body)> Sent { get; } = new();
        public Task SendAsync(string toAddress, string subject, string body, CancellationToken cancellationToken = default)
        {
            Sent.Add((toAddress, body));
            return Task.CompletedTask;
        }

        public string Code => System.Text.RegularExpressions.Regex.Match(Sent[^1].Body, @"\b\d{6}\b").Value;
    }

    // Only EmailExistsAsync is used.
    public class Users : DispatchProxy
    {
        public bool Taken { get; set; }
        protected override object? Invoke(MethodInfo? method, object?[]? args) =>
            method!.Name == nameof(IUserRepository.EmailExistsAsync) ? Task.FromResult(Taken) : throw new NotSupportedException(method.Name);
    }

    private static (EmailChangeConfirmation Service, Mail Mail) Create(bool taken = false)
    {
        var users = DispatchProxy.Create<IUserRepository, Users>();
        ((Users)(object)users).Taken = taken;
        var mail = new Mail();
        return (new EmailChangeConfirmation(users, mail, new MemoryCache(new MemoryCacheOptions()), new AttemptLimiter()), mail);
    }

    [Fact]
    public async Task The_code_goes_to_the_new_address_and_only_it_finishes_the_change()
    {
        var (service, mail) = Create();
        var user = Guid.NewGuid();

        await Assert.ThrowsAsync<EmailConfirmationRequiredException>(() => service.RequireAsync(user, "New@School.test", null));
        Assert.Equal("new@school.test", mail.Sent.Single().To);

        await service.RequireAsync(user, "new@school.test", mail.Code);
        // Used once.
        await Assert.ThrowsAsync<EmailConfirmationRequiredException>(() => service.RequireAsync(user, "new@school.test", mail.Code));
    }

    [Fact]
    public async Task A_code_for_one_address_cannot_confirm_another()
    {
        var (service, mail) = Create();
        var user = Guid.NewGuid();
        await Assert.ThrowsAsync<EmailConfirmationRequiredException>(() => service.RequireAsync(user, "mine@school.test", null));

        await Assert.ThrowsAsync<EmailConfirmationRequiredException>(() => service.RequireAsync(user, "other@school.test", mail.Code));
    }

    [Fact]
    public async Task An_address_already_in_use_gets_no_code()
    {
        var (service, mail) = Create(taken: true);

        await Assert.ThrowsAsync<DuplicateEmailException>(() => service.RequireAsync(Guid.NewGuid(), "someone@school.test", null));
        Assert.Empty(mail.Sent);
    }
}
