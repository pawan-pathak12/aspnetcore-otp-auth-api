using Microsoft.AspNetCore.Http;
using UserAuth.Api.Helpers;

namespace UserAuthWithOTP.Unit.Helpers
{
    [TestClass]
    public class CookieOptionsHelperTests
    {
        [TestMethod]
        public void RefreshTokenCookie_WhenCalled_SetsExpectedSecurityAndRoutingOptions()
        {
            // Arrange
            var expiry = new DateTime(2026, 12, 12, 10, 30, 0, DateTimeKind.Utc);

            // Act
            var options = CookieOptionsHelper.RefreshTokenCookie(expiry);

            // Assert
            Assert.IsNotNull(options);
            Assert.IsTrue(options.HttpOnly);
            Assert.IsFalse(options.Secure);
            Assert.AreEqual(SameSiteMode.Lax, options.SameSite);
            Assert.AreEqual("/", options.Path);
            Assert.AreEqual(new DateTimeOffset(expiry), options.Expires);
        }

        [TestMethod]
        public void RefreshTokenCookie_WhenExpiryIsFutureUtc_PreservesExactTimestamp()
        {
            // Arrange
            var expiry = DateTime.UtcNow.AddDays(7);

            // Act
            var options = CookieOptionsHelper.RefreshTokenCookie(expiry);

            // Assert
            Assert.IsTrue(options.Expires.HasValue);
            Assert.AreEqual(new DateTimeOffset(expiry), options.Expires.Value);
        }

        [TestMethod]
        public void RefreshTokenCookie_WhenExpiryIsInThePast_StillPreservesExpiryForDeletionOrExpiration()
        {
            // Arrange
            var expiry = DateTime.UtcNow.AddDays(-1);

            // Act
            var options = CookieOptionsHelper.RefreshTokenCookie(expiry);

            // Assert
            Assert.IsTrue(options.Expires.HasValue);
            Assert.AreEqual(new DateTimeOffset(expiry), options.Expires.Value);
        }
    }
}
