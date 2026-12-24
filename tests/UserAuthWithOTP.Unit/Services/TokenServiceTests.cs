using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using UserAuth.Api.Entities;
using UserAuth.Api.Services;

namespace UserAuthWithOTP.Unit.Services
{
    [TestClass]
    public class TokenServiceTests
    {
        private const string TestSigningKey = "this-is-a-deterministic-test-signing-key-1234567890";
        private const string TestIssuer = "UserAuth.Api.Tests";
        private const string TestAudience = "UserAuth.Api.Clients";
        private const int TestExpiryMinutes = 15;

        private TokenService _tokenService = null!;

        [TestInitialize]
        public void TestInit()
        {
            _tokenService = CreateTokenService(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = TestSigningKey,
                ["Jwt:Issuer"] = TestIssuer,
                ["Jwt:Audience"] = TestAudience,
                ["Jwt:ExpiresInMinutes"] = TestExpiryMinutes.ToString()
            });
        }

        #region Positive Path

        [TestMethod]
        public void GenerateAccessToken_WhenUserIsValid_ReturnsSignedJwtWithExpectedClaims()
        {
            // Arrange
            var user = CreateUser(id: 42, email: "alice@example.com", role: "Admin");
            var beforeGeneration = DateTime.UtcNow;

            // Act
            var tokenString = _tokenService.GenerateAccessToken(user);
            var afterGeneration = DateTime.UtcNow;

            // Assert
            Assert.IsFalse(string.IsNullOrWhiteSpace(tokenString));

            var handler = new JwtSecurityTokenHandler();
            Assert.IsTrue(handler.CanReadToken(tokenString));

            var jwt = handler.ReadJwtToken(tokenString);
            Assert.AreEqual(TestIssuer, jwt.Issuer);
            CollectionAssert.Contains(jwt.Audiences.ToList(), TestAudience);
            Assert.AreEqual(SecurityAlgorithms.HmacSha256, jwt.Header.Alg);

            Assert.AreEqual("42", jwt.Claims.First(c => c.Type == JwtRegisteredClaimNames.Sub).Value);
            Assert.AreEqual("alice@example.com", jwt.Claims.First(c => c.Type == JwtRegisteredClaimNames.Email).Value);
            Assert.AreEqual("Admin", jwt.Claims.First(c => c.Type == ClaimTypes.Role).Value);

            var jti = jwt.Claims.First(c => c.Type == JwtRegisteredClaimNames.Jti).Value;
            Assert.IsTrue(Guid.TryParse(jti, out _));

            Assert.IsTrue(jwt.ValidTo >= beforeGeneration.AddMinutes(TestExpiryMinutes).AddSeconds(-2));
            Assert.IsTrue(jwt.ValidTo <= afterGeneration.AddMinutes(TestExpiryMinutes).AddSeconds(2));
        }

        [TestMethod]
        public void GenerateAccessToken_WhenValidatedWithConfiguredParameters_Succeeds()
        {
            // Arrange
            var user = CreateUser(id: 7, email: "bob@example.com", role: "User");
            var tokenString = _tokenService.GenerateAccessToken(user);
            var handler = new JwtSecurityTokenHandler();
            var validationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = TestIssuer,
                ValidateAudience = true,
                ValidAudience = TestAudience,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestSigningKey)),
                ClockSkew = TimeSpan.Zero
            };

            // Act
            var principal = handler.ValidateToken(tokenString, validationParameters, out var validatedToken);

            // Assert
            Assert.IsNotNull(principal);
            Assert.IsNotNull(validatedToken);
            Assert.AreEqual("User", principal.FindFirst(ClaimTypes.Role)?.Value);
        }

        [TestMethod]
        public void GenerateAccessToken_WhenCalledTwiceForSameUser_GeneratesDistinctJtiValues()
        {
            // Arrange
            var user = CreateUser(id: 99, email: "repeat@example.com", role: "User");
            var handler = new JwtSecurityTokenHandler();

            // Act
            var firstToken = handler.ReadJwtToken(_tokenService.GenerateAccessToken(user));
            var secondToken = handler.ReadJwtToken(_tokenService.GenerateAccessToken(user));

            // Assert
            var firstJti = firstToken.Claims.First(c => c.Type == JwtRegisteredClaimNames.Jti).Value;
            var secondJti = secondToken.Claims.First(c => c.Type == JwtRegisteredClaimNames.Jti).Value;
            Assert.AreNotEqual(firstJti, secondJti);
        }

        [TestMethod]
        public void GenerateRefreshTokenAsync_WhenCalled_ReturnsValid64ByteBase64String()
        {
            // Act
            var refreshToken = _tokenService.GenerateRefreshTokenAsync();

            // Assert
            Assert.IsFalse(string.IsNullOrWhiteSpace(refreshToken));
            var rawBytes = Convert.FromBase64String(refreshToken);
            Assert.HasCount(64, rawBytes);
        }

        [TestMethod]
        public void GenerateRefreshTokenAsync_WhenCalledMultipleTimes_ProducesUniqueTokens()
        {
            // Arrange
            const int sampleSize = 10;
            var tokens = new HashSet<string>();

            // Act
            for (int i = 0; i < sampleSize; i++)
            {
                tokens.Add(_tokenService.GenerateRefreshTokenAsync());
            }

            // Assert
            Assert.HasCount(sampleSize, tokens);
        }

        [TestMethod]
        public void HashToken_WhenGivenSameInput_ReturnsExpectedSha256Base64Hash()
        {
            // Arrange
            const string rawToken = "sample-refresh-token-value";
            using var sha256 = SHA256.Create();
            var expectedHash = Convert.ToBase64String(sha256.ComputeHash(Encoding.UTF8.GetBytes(rawToken)));

            // Act
            var firstResult = _tokenService.HashToken(rawToken);
            var secondResult = _tokenService.HashToken(rawToken);

            // Assert
            Assert.AreEqual(expectedHash, firstResult);
            Assert.AreEqual(firstResult, secondResult);
        }

        [TestMethod]
        [DataRow("token-alpha", "token-beta")]
        [DataRow("CaseToken", "casetoken")]
        [DataRow("", " ")]
        [DataRow("unicode-🔐", "unicode-🔑")]
        public void HashToken_WhenGivenDifferentInputs_ReturnsDistinctHashes(string firstInput, string secondInput)
        {
            // Act
            var firstHash = _tokenService.HashToken(firstInput);
            var secondHash = _tokenService.HashToken(secondInput);

            // Assert
            Assert.AreNotEqual(firstHash, secondHash);
        }

        #endregion

        #region Negative Path

        [TestMethod]
        public void GenerateAccessToken_WhenSigningKeyMissing_ThrowsArgumentNullException()
        {
            // Arrange
            var service = CreateTokenService(new Dictionary<string, string?>
            {
                ["Jwt:Issuer"] = TestIssuer,
                ["Jwt:Audience"] = TestAudience,
                ["Jwt:ExpiresInMinutes"] = TestExpiryMinutes.ToString()
            });
            var user = CreateUser(id: 1, email: "nokey@example.com", role: "User");

            // Act & Assert
            Assert.ThrowsExactly<ArgumentNullException>(() => service.GenerateAccessToken(user));
        }

        [TestMethod]
        public void GenerateAccessToken_WhenExpiresInMinutesIsInvalid_ThrowsFormatException()
        {
            // Arrange
            var service = CreateTokenService(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = TestSigningKey,
                ["Jwt:Issuer"] = TestIssuer,
                ["Jwt:Audience"] = TestAudience,
                ["Jwt:ExpiresInMinutes"] = "not-a-number"
            });
            var user = CreateUser(id: 1, email: "badexpiry@example.com", role: "User");

            // Act & Assert
            Assert.ThrowsExactly<FormatException>(() => service.GenerateAccessToken(user));
        }

        [TestMethod]
        public void GenerateAccessToken_WhenValidatedWithWrongKey_ThrowsSecurityTokenInvalidSignatureException()
        {
            // Arrange
            var user = CreateUser(id: 5, email: "wrongkey@example.com", role: "User");
            var tokenString = _tokenService.GenerateAccessToken(user);
            var handler = new JwtSecurityTokenHandler();
            var validationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = TestIssuer,
                ValidateAudience = true,
                ValidAudience = TestAudience,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(
                    Encoding.UTF8.GetBytes("a-completely-different-signing-key-9876543210"))
            };

            // Act & Assert
            Assert.ThrowsExactly<SecurityTokenSignatureKeyNotFoundException>(
                () => handler.ValidateToken(tokenString, validationParameters, out _));
        }

        [TestMethod]
        public void HashToken_WhenInputIsNull_ThrowsArgumentNullException()
        {
            // Act & Assert
            Assert.ThrowsExactly<ArgumentNullException>(() => _tokenService.HashToken(null!));
        }

        #endregion

        private static TokenService CreateTokenService(IDictionary<string, string?> values)
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(values)
                .Build();

            return new TokenService(configuration);
        }

        private static User CreateUser(int id, string email, string role)
        {
            return new User
            {
                Id = id,
                Email = email,
                Password = "HashedPasswordValue",
                Role = role,
                IsActive = true,
                IsVerified = true
            };
        }
    }
}
