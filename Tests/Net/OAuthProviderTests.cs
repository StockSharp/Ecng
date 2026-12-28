namespace Ecng.Tests.Net;

using Ecng.Net;

[TestClass]
public class OAuthProviderTests : BaseTestClass
{
	private sealed record Token(string Value, DateTime? Expires = null) : IOAuthToken;

	private sealed class LegacyProvider : IOAuthProvider
	{
		public (long Id, bool Demo, CancellationToken Cancellation)? Request { get; private set; }

		public Task<IOAuthToken> RequestToken(long socialId, bool isDemo, CancellationToken cancellationToken)
		{
			Request = (socialId, isDemo, cancellationToken);
			return Task.FromResult<IOAuthToken>(new Token("cached"));
		}
	}

	[TestMethod]
	public async Task NormalRequestUsesExistingProvider()
	{
		var legacy = new LegacyProvider();
		IOAuthProvider provider = legacy;

		var token = await provider.RequestToken(42, true, forceInteractive: false, CancellationToken);

		AreEqual("cached", token.Value);
		AreEqual((42L, true, CancellationToken), legacy.Request.Value);
	}

	[TestMethod]
	public async Task ForcedSignInCannotReuseALegacyToken()
	{
		var legacy = new LegacyProvider();
		IOAuthProvider provider = legacy;

		await ThrowsAsync<NotSupportedException>(() => provider.RequestToken(42, false, forceInteractive: true, CancellationToken));

		IsNull(legacy.Request);
	}
}
