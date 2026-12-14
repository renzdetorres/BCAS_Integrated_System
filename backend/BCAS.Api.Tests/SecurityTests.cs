using System.ComponentModel.DataAnnotations;
using BCAS.Api.Models;
using BCAS.Api.Services;
using Microsoft.AspNetCore.Http;

namespace BCAS.Api.Tests;

public class AttemptLimiterTests
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    private sealed class Clock
    {
        public DateTime Now { get; set; } = new(2026, 10, 16, 8, 0, 0, DateTimeKind.Utc);
    }

    [Fact]
    public void Attempts_are_allowed_up_to_the_limit_then_refused()
    {
        var limiter = new AttemptLimiter();

        for (var i = 0; i < 3; i++) Assert.True(limiter.TryRecord("k", 3, Window));
        Assert.False(limiter.TryRecord("k", 3, Window));
    }

    [Fact]
    public void A_refused_attempt_is_not_recorded()
    {
        var limiter = new AttemptLimiter();
        for (var i = 0; i < 3; i++) limiter.TryRecord("k", 3, Window);

        limiter.TryRecord("k", 3, Window);

        Assert.Equal(3, limiter.Count("k", Window));
    }

    [Fact]
    public void Keys_are_independent()
    {
        var limiter = new AttemptLimiter();
        for (var i = 0; i < 3; i++) limiter.TryRecord("a", 3, Window);

        Assert.False(limiter.TryRecord("a", 3, Window));
        Assert.True(limiter.TryRecord("b", 3, Window));
    }

    [Fact]
    public void Attempts_expire_once_the_window_has_passed()
    {
        var clock = new Clock();
        var limiter = new AttemptLimiter(() => clock.Now);
        for (var i = 0; i < 3; i++) limiter.TryRecord("k", 3, Window);
        Assert.False(limiter.TryRecord("k", 3, Window));

        clock.Now = clock.Now.AddMinutes(10).AddSeconds(1);

        Assert.True(limiter.TryRecord("k", 3, Window));
    }

    [Fact]
    public void Clear_forgets_a_key()
    {
        var limiter = new AttemptLimiter();
        for (var i = 0; i < 5; i++) limiter.Record("k", Window);

        limiter.Clear("k");

        Assert.Equal(0, limiter.Count("k", Window));
    }

    [Fact]
    public void Retry_after_is_the_time_until_the_oldest_attempt_expires()
    {
        var clock = new Clock();
        var limiter = new AttemptLimiter(() => clock.Now);
        limiter.Record("k", Window);
        clock.Now = clock.Now.AddMinutes(4);
        limiter.Record("k", Window);

        // The first attempt drops out 10 minutes after it was made: 6 minutes from now.
        Assert.Equal(360, limiter.SecondsUntilFree("k", Window));
        Assert.Equal(0, limiter.SecondsUntilFree("unknown", Window));
    }
}

public class JwtSigningKeyTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("REPLACE_WITH_A_RANDOM_SECRET_AT_LEAST_32_BYTES_LONG")]
    [InlineData("replace_with_something_long_enough_to_pass_the_length_check")]
    [InlineData("tooshort")]
    public void A_missing_placeholder_or_short_key_is_rejected(string key)
    {
        Assert.NotNull(new JwtOptions { SigningKey = key }.SigningKeyProblem());
    }

    [Fact]
    public void A_long_random_key_is_accepted()
    {
        Assert.Null(new JwtOptions { SigningKey = "k7Tq0vZ9mP2xW4rB6nC8dF1gH3jL5sA7eU9yI0oQ=" }.SigningKeyProblem());
    }
}

public class AuthCookiePolicyTests
{
    [Fact]
    public void A_site_served_over_https_gets_a_secure_lax_cookie()
    {
        var (secure, sameSite) = new AuthCookieOptions { RequireHttps = false }.Resolve(requestIsHttps: true, isDevelopment: false);

        Assert.True(secure);
        Assert.Equal(SameSiteMode.Lax, sameSite);
    }

    [Fact]
    public void The_default_in_production_is_lax_not_none()
    {
        // The old default (RequireHttps true) meant SameSite=None, which lets other sites act as a signed-in user.
        var (_, sameSite) = new AuthCookieOptions().Resolve(requestIsHttps: true, isDevelopment: false);

        Assert.Equal(SameSiteMode.Lax, sameSite);
    }

    [Fact]
    public void Local_development_with_split_origins_keeps_none_and_secure()
    {
        var (secure, sameSite) = new AuthCookieOptions { RequireHttps = true }.Resolve(requestIsHttps: false, isDevelopment: true);

        Assert.True(secure);
        Assert.Equal(SameSiteMode.None, sameSite);
    }

    [Fact]
    public void Plain_http_gets_a_lax_cookie_that_is_not_marked_secure()
    {
        var (secure, sameSite) = new AuthCookieOptions { RequireHttps = false }.Resolve(requestIsHttps: false, isDevelopment: true);

        Assert.False(secure);
        Assert.Equal(SameSiteMode.Lax, sameSite);
    }

    [Theory]
    [InlineData("None", SameSiteMode.None, true)]
    [InlineData("strict", SameSiteMode.Strict, true)]
    [InlineData("Lax", SameSiteMode.Lax, true)]
    public void An_explicit_setting_wins_and_none_is_always_secure(string setting, SameSiteMode expected, bool secureOverHttps)
    {
        var (secure, sameSite) = new AuthCookieOptions { SameSite = setting }.Resolve(requestIsHttps: true, isDevelopment: false);

        Assert.Equal(expected, sameSite);
        Assert.Equal(secureOverHttps, secure);
        Assert.True(new AuthCookieOptions { SameSite = "None" }.Resolve(requestIsHttps: false, isDevelopment: false).Secure);
    }
}

public class StrongPasswordTests
{
    [Theory]
    [InlineData("password")]
    [InlineData("Password123")]
    [InlineData("12345678")]
    [InlineData("qwerty123")]
    [InlineData("aaaaaaaa")]
    [InlineData("abcdefgh")]
    [InlineData("98765432")]
    [InlineData("BCAS2026")]
    // Dressed-up versions of the same thing: spaces, symbols, look-alike characters, a year or a short run added on.
    [InlineData("password 123")]
    [InlineData("Password123!")]
    [InlineData("P@ssw0rd!")]
    [InlineData("p a s s w o r d 1")]
    [InlineData("Qwerty12345")]
    [InlineData("Admin@12345")]
    [InlineData("iloveyou2026")]
    [InlineData("Welcome 2026")]
    [InlineData("Batangas@2026")]
    [InlineData("Student2026")]
    [InlineData("Applicant123")]
    [InlineData("1q2w3e4r5t")]
    [InlineData("12345abc")]
    [InlineData("aaaa1111")]
    [InlineData("9876543210")]
    public void Common_repeated_and_straight_run_passwords_are_guessable(string password)
    {
        Assert.True(StrongPasswordAttribute.IsGuessable(password, null));
    }

    [Theory]
    [InlineData("Verify#12345")]
    [InlineData("tulip-River-88")]
    [InlineData("N0t-So-Simple!")]
    [InlineData("Zq7!mK2#vR9pLw")]
    [InlineData("BlueTiger#58")]
    [InlineData("mango-Sunset-47")]
    [InlineData("Kape at Pandesal 9")]
    public void Ordinary_passwords_are_accepted(string password)
    {
        Assert.False(StrongPasswordAttribute.IsGuessable(password, null));
    }

    [Theory]
    [InlineData("A1!b@example.com", "A1!b@example.com")]        // the whole email
    [InlineData("a1!b@EXAMPLE.com", "A1!b@example.com")]        // any letter case
    [InlineData("Zq7!mK2#vR9", "Zq7!mK2#vR9@example.com")]      // the username, before the @
    public void A_password_that_is_the_email_or_username_is_refused(string password, string email)
    {
        Assert.True(StrongPasswordAttribute.MatchesAccount(password, email));
        Assert.Contains("can't be the same as your email or username", StrongPasswordAttribute.Check(password, email));
    }

    [Fact]
    public void A_password_that_only_contains_the_email_name_is_not_the_same_as_it()
    {
        Assert.True(StrongPasswordAttribute.MatchesAccount("zq7!mk2#vr9", "Zq7!mK2#vR9@example.com")); // letter case is ignored
        Assert.False(StrongPasswordAttribute.MatchesAccount("Zq7!mK2#vR9pLw", "Zq7!mK2#vR9@example.com"));
        Assert.False(StrongPasswordAttribute.MatchesAccount("anything", null));
        Assert.False(StrongPasswordAttribute.MatchesAccount("anything", ""));
    }

    [Theory]
    [InlineData("Tulip-River-88")]
    [InlineData("N0t-So-Simple!")]
    [InlineData("Zq7!mK2#vR9pLw")]
    [InlineData("BlueTiger#58")]
    [InlineData("Verify#12345")]
    [InlineData("Mango_Sunset47")]
    [InlineData("Kape&Pandesal9")]
    public void Passwords_that_meet_every_rule_are_accepted(string password)
    {
        Assert.Null(StrongPasswordAttribute.Check(password, "maria.santos@gmail.com", "Maria", "Santos"));
    }

    [Fact]
    public void A_password_built_from_the_persons_own_name_is_guessable()
    {
        Assert.True(StrongPasswordAttribute.IsGuessable("Maria2026", null, "Maria", "Santos"));
        Assert.True(StrongPasswordAttribute.IsGuessable("santos#1999", null, "Maria", "Santos"));
        Assert.False(StrongPasswordAttribute.IsGuessable("tulip-River-88", null, "Maria", "Santos"));
    }

    [Theory]
    // Applicants: one rule at a time, in the order the policy lists them.
    [InlineData("987-654-321", "at least one letter")]
    [InlineData("Tulip-River!!", "number (0–9)")]
    [InlineData("Tulip River-88", "can't contain spaces")]
    // Every rule met, but still one of the first passwords anyone tries.
    [InlineData("password123", "harder to guess")]
    [InlineData("qwerty12345", "harder to guess")]
    [InlineData("Welcome@2026", "harder to guess")]
    public void The_message_says_what_to_change(string password, string expected)
    {
        Assert.Contains(expected, StrongPasswordAttribute.Check(password, null));
    }

    [Theory]
    [InlineData("tulipriver88")] // no capital letter and no symbol
    [InlineData("KAPETAYO47")]
    [InlineData("mangosunset47")]
    public void An_applicant_needs_only_letters_and_a_number(string password)
    {
        Assert.Null(StrongPasswordAttribute.Check(password, "a.b@gmail.com", "A", "B"));
    }

    [Theory]
    [InlineData("tulip-river-88", "uppercase letter (A–Z)")]
    [InlineData("TULIP-RIVER-88", "lowercase letter (a–z)")]
    [InlineData("Tulip-River!!", "number (0–9)")]
    public void Staff_also_need_both_letter_cases(string password, string expected)
    {
        Assert.Contains(expected, StrongPasswordAttribute.Check(password, null, staff: true));
    }

    [Fact]
    public void Staff_need_no_symbol_and_the_staff_account_request_uses_the_staff_rule()
    {
        Assert.Null(StrongPasswordAttribute.Check("TulipRiver88", null, staff: true));

        static bool Valid(string password)
        {
            var request = new ProvisionStaffRequest { FirstName = "A", LastName = "B", Email = "a.b@gmail.com", Password = password, Role = "Evaluator" };
            var results = new List<ValidationResult>();
            Validator.TryValidateObject(request, new ValidationContext(request), results, validateAllProperties: true);
            return !results.Any(r => r.MemberNames.Contains(nameof(ProvisionStaffRequest.Password)) || r.ErrorMessage!.Contains("password"));
        }

        Assert.True(Valid("TulipRiver88"));
        Assert.False(Valid("tulipriver88"));
    }

    [Theory]
    [InlineData("tulip-River-88")]
    [InlineData("Zq7!mK2#vR9pLw")]
    public void An_acceptable_password_has_no_problem(string password)
    {
        Assert.Null(StrongPasswordAttribute.Check(password, "a.b@gmail.com", "A", "B"));
    }

    [Fact]
    public void A_password_built_from_the_email_name_is_guessable()
    {
        Assert.True(StrongPasswordAttribute.IsGuessable("maria.santos2026!", "maria.santos@gmail.com"));
        Assert.False(StrongPasswordAttribute.IsGuessable("tulip-River-88", "maria.santos@gmail.com"));
        // A very short email name is too common to count (it would reject innocent passwords).
        Assert.False(StrongPasswordAttribute.IsGuessable("abXcdYef9!", "ab@gmail.com"));
    }

    [Fact]
    public void The_registration_request_is_rejected_with_a_readable_message()
    {
        var weak = new RegisterRequest { FirstName = "A", LastName = "B", Email = "a.b@gmail.com", Password = "Password123!" };
        var results = new List<ValidationResult>();

        Assert.False(Validator.TryValidateObject(weak, new ValidationContext(weak), results, validateAllProperties: true));
        Assert.Contains(results, r => r.ErrorMessage!.Contains("harder to guess"));

        var fine = new RegisterRequest { FirstName = "A", LastName = "B", Email = "a.b@gmail.com", Password = "tulip-River-88" };
        Assert.True(Validator.TryValidateObject(fine, new ValidationContext(fine), new List<ValidationResult>(), validateAllProperties: true));
    }
}
