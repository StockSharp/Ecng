namespace Ecng.Net;

/// <summary>
/// Provider for OAuth.
/// </summary>
public interface IOAuthProvider
{
	/// <summary>
	/// Request token.
	/// </summary>
	/// <param name="socialId">The social ID.</param>
	/// <param name="isDemo">Sandbox mode.</param>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>
	/// The task representing the request for the OAuth token.
	/// </returns>
	Task<IOAuthToken> RequestToken(long socialId, bool isDemo, CancellationToken cancellationToken);

	/// <summary>
	/// Requests a token, optionally requiring a new interactive sign-in.
	/// </summary>
	/// <param name="socialId">The service identifier.</param>
	/// <param name="isDemo">Whether to use the sandbox.</param>
	/// <param name="forceInteractive">Require a new sign-in even if a token can be reused or refreshed.</param>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>The token returned by the provider.</returns>
	/// <exception cref="NotSupportedException">The provider cannot force interactive sign-in.</exception>
	Task<IOAuthToken> RequestToken(long socialId, bool isDemo, bool forceInteractive, CancellationToken cancellationToken)
		=> forceInteractive
			? throw new NotSupportedException()
			: RequestToken(socialId, isDemo, cancellationToken);
}