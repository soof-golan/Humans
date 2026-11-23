using Humans.Users.Contracts;
using Humans.Base.Interfaces;
using Humans.Users.Data.Repositories;

namespace Humans.Users.Services;

internal sealed class ProfileService(IUserService userService,
    IFileStorage fileStorage, IUserRepository userRepository) : IProfilePictureService
{
    public Task<IReadOnlyList<ProfileChildRowWithoutUser>> GetProfileChildRowsWithoutUserAsync(CancellationToken ct = default) =>
        userRepository.GetProfileChildRowsWithoutUserAsync(ct);

    public Task<int> AssignProfileChildOwnersAsync(IReadOnlyDictionary<Guid, Guid> ownerByRowId, CancellationToken ct = default) =>
        userRepository.AssignProfileChildOwnersAsync(ownerByRowId, ct);

    /// <summary>
    /// Answers from the cached UserInfo, which every profile save and merge refreshes. GDPR gate: a cleared content
    /// type leaves no file key, so nothing is served from disk once cleared.
    /// </summary>
    public async Task<(byte[] Data, string ContentType)?> GetProfilePictureAsync(
        Guid userId, CancellationToken ct = default)
    {
        var profile = (await userService.GetRawUserInfoAsync(userId, ct))?.Profile;
        if (profile is not { ProfilePictureFileKey: { } key, ProfilePictureContentType: { } contentType })
        {
            return null;
        }

        var fsBytes = await fileStorage.TryReadAsync(key, ct);
        return fsBytes is not null ? (fsBytes, contentType) : null;
    }
}
