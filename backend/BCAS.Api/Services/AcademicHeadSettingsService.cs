using BCAS.Api.Data;
using BCAS.Api.Exceptions;
using BCAS.Api.Mapping;
using BCAS.Api.Models;

namespace BCAS.Api.Services;

public class AcademicHeadSettingsService : IAcademicHeadSettingsService
{
    private readonly IUserRepository _userRepository;
    private readonly IAuthService _authService;
    private readonly ILogger<AcademicHeadSettingsService> _logger;

    private readonly IEmailChangeConfirmation _confirmation;

    public AcademicHeadSettingsService(
        IEmailChangeConfirmation confirmation, IUserRepository userRepository, IAuthService authService, ILogger<AcademicHeadSettingsService> logger)
    {
        _confirmation = confirmation;
        _userRepository = userRepository;
        _authService = authService;
        _logger = logger;
    }

    public async Task<UserProfileResponse> GetMyProfileAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await _userRepository.GetByIdAsync(userId, cancellationToken)
            ?? throw new UserNotFoundException(userId);

        return user.ToProfileResponse();
    }

    public async Task<UserProfileResponse> UpdateMyProfileAsync(
        Guid userId,
        UpdateMyProfileRequest request,
        CancellationToken cancellationToken = default)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();

        // A changed email needs the current password (and tells the old address), so a stolen session can't hijack the account.
        var oldEmail = await _authService.AuthorizeEmailChangeAsync(userId, normalizedEmail, request.CurrentPassword, cancellationToken);
        if (oldEmail is not null)
        {
            // Nothing is saved until the code sent to the new address comes back.
            await _confirmation.RequireAsync(userId, normalizedEmail, request.EmailCode, cancellationToken);
        }

        var user = await _userRepository.UpdateProfileAsync(
            userId,
            request.FirstName.Trim(),
            request.LastName.Trim(),
            normalizedEmail,
            cancellationToken) ?? throw new UserNotFoundException(userId);

        _logger.LogInformation("Account {UserId} updated its own profile: Email={Email}", userId, user.Email);

        if (oldEmail is not null)
        {
            _authService.NotifyEmailChanged(oldEmail, user.FirstName, user.Email);
        }

        return user.ToProfileResponse();
    }

    public Task<LoginResult> ChangeMyPasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken cancellationToken = default) =>
        _authService.ChangePasswordAsync(userId, request, cancellationToken);
}
