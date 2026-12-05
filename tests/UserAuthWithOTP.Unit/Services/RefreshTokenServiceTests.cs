using Moq;
using UserAuth.Api.Data;
using UserAuth.Api.Entities;
using UserAuth.Api.Interfaces.Repository;
using UserAuth.Api.Repository.InMemory;
using UserAuth.Api.Services;

namespace UserAuthWithOTP.Unit.Services
{
    [TestClass]
    public class RefreshTokenServiceTests
    {
        private InMemoryDbContext _dbContext = null!;
        private InMemoryRefreshTokenRepo _tokenRepo = null!;
        private RefreshTokenService _service = null!;

        [TestInitialize]
        public void TestInit()
        {
            _dbContext = new InMemoryDbContext();
            _tokenRepo = new InMemoryRefreshTokenRepo(_dbContext);
            _service = new RefreshTokenService(_tokenRepo);
        }

        #region Positive Path

        [TestMethod]
        public async Task CreateTokenAsync_WhenValid_ReturnsTrueAndStoresToken()
        {
            // Arrange
            var token = CreateToken(userId: 1, tokenHash: "hash-create-1");

            // Act
            var result = await _service.CreateTokenAsync(token);

            // Assert
            Assert.IsTrue(result);
            Assert.IsGreaterThan(0, token.Id);
            var stored = await _tokenRepo.GetByIdAsync(token.Id);
            Assert.IsNotNull(stored);
            Assert.AreEqual("hash-create-1", stored.TokenHash);
        }

        [TestMethod]
        public async Task ValidateTokenAsync_WhenTokenExists_ReturnsToken()
        {
            // Arrange
            var token = CreateToken(userId: 2, tokenHash: "hash-validate-1");
            await _tokenRepo.AddAsync(token);

            // Act
            var result = await _service.ValidateTokenAsync("hash-validate-1");

            // Assert
            Assert.IsNotNull(result);
            Assert.AreEqual(token.Id, result.Id);
            Assert.AreEqual(2, result.UserId);
        }

        [TestMethod]
        public async Task GetUserTokensAsync_WhenMultipleUsersHaveTokens_ReturnsOnlyMatchingUserTokens()
        {
            // Arrange
            await _tokenRepo.AddAsync(CreateToken(userId: 10, tokenHash: "user10-a"));
            await _tokenRepo.AddAsync(CreateToken(userId: 10, tokenHash: "user10-b"));
            await _tokenRepo.AddAsync(CreateToken(userId: 20, tokenHash: "user20-a"));

            // Act
            var result = (await _service.GetUserTokensAsync(10)).ToList();

            // Assert
            Assert.HasCount(2, result);
            Assert.IsTrue(result.All(t => t.UserId == 10));
        }

        [TestMethod]
        public async Task RevokeTokenAsync_WhenTokenExists_ReturnsTrueAndMarksRevoked()
        {
            // Arrange
            var token = CreateToken(userId: 3, tokenHash: "hash-revoke-1");
            var tokenId = await _tokenRepo.AddAsync(token);

            // Act
            var result = await _service.RevokeTokenAsync(tokenId);

            // Assert
            Assert.IsTrue(result);
            var stored = await _tokenRepo.GetByIdAsync(tokenId);
            Assert.IsNotNull(stored);
            Assert.IsTrue(stored.IsRevoked);
            Assert.IsNotNull(stored.RevokedAt);
        }

        [TestMethod]
        public async Task DeleteTokenAsync_WhenTokenExists_ReturnsTrueAndRemovesToken()
        {
            // Arrange
            var token = CreateToken(userId: 4, tokenHash: "hash-delete-1");
            var tokenId = await _tokenRepo.AddAsync(token);

            // Act
            var result = await _service.DeleteTokenAsync(tokenId);

            // Assert
            Assert.IsTrue(result);
            Assert.IsNull(await _tokenRepo.GetByIdAsync(tokenId));
        }

        [TestMethod]
        public async Task GetDataByTokenAsync_WhenActiveTokenAndUserExist_ReturnsTokenWithUser()
        {
            // Arrange
            var user = new User
            {
                Id = 5,
                Email = "owner@example.com",
                Password = "HashedPassword",
                Role = "User",
                IsActive = true,
                IsVerified = true
            };
            _dbContext.Users.Add(user);
            await _tokenRepo.AddAsync(CreateToken(userId: 5, tokenHash: "hash-with-user"));

            // Act
            var result = await _service.GetDataByTokenAsync("hash-with-user");

            // Assert
            Assert.IsNotNull(result);
            Assert.IsNotNull(result.User);
            Assert.AreEqual(user.Email, result.User.Email);
        }

        [TestMethod]
        public async Task UpdateAsync_WhenTokenExists_ReturnsTrueAndUpdatesFields()
        {
            // Arrange
            var token = CreateToken(userId: 6, tokenHash: "hash-before-update");
            var tokenId = await _tokenRepo.AddAsync(token);
            var revokedAt = DateTime.UtcNow;
            var newExpiry = DateTime.UtcNow.AddDays(14);
            var updated = new RefreshToken
            {
                Id = tokenId,
                UserId = 6,
                TokenHash = "hash-after-update",
                IsRevoked = true,
                RevokedAt = revokedAt,
                ExpiredAt = newExpiry
            };

            // Act
            var result = await _service.UpdateAsync(tokenId, updated);

            // Assert
            Assert.IsTrue(result);
            var stored = await _tokenRepo.GetByIdAsync(tokenId);
            Assert.IsNotNull(stored);
            Assert.IsTrue(stored.IsRevoked);
            Assert.AreEqual(revokedAt, stored.RevokedAt);
            Assert.AreEqual(newExpiry, stored.ExpiredAt);
        }

        #endregion

        #region Negative Path

        [TestMethod]
        [DataRow(0)]
        [DataRow(-1)]
        public async Task CreateTokenAsync_WhenRepositoryReturnsNonPositiveId_ReturnsFalse(int returnedId)
        {
            // Arrange
            var repoMock = new Mock<IRefreshTokenRepository>();
            var token = CreateToken(userId: 1, tokenHash: "hash-fail");
            repoMock.Setup(r => r.AddAsync(token)).ReturnsAsync(returnedId);
            var service = new RefreshTokenService(repoMock.Object);

            // Act
            var result = await service.CreateTokenAsync(token);

            // Assert
            Assert.IsFalse(result);
            repoMock.Verify(r => r.AddAsync(token), Times.Once);
        }

        [TestMethod]
        public async Task ValidateTokenAsync_WhenTokenDoesNotExist_ReturnsNull()
        {
            // Act
            var result = await _service.ValidateTokenAsync("missing-hash");

            // Assert
            Assert.IsNull(result);
        }

        [TestMethod]
        public async Task GetUserTokensAsync_WhenUserHasNoTokens_ReturnsEmptyCollection()
        {
            // Act
            var result = await _service.GetUserTokensAsync(999);

            // Assert
            Assert.IsNotNull(result);
            Assert.AreEqual(0, result.Count());
        }

        [TestMethod]
        public async Task RevokeTokenAsync_WhenTokenDoesNotExist_ReturnsFalse()
        {
            // Act
            var result = await _service.RevokeTokenAsync(999);

            // Assert
            Assert.IsFalse(result);
        }

        [TestMethod]
        public async Task DeleteTokenAsync_WhenTokenDoesNotExist_ReturnsFalse()
        {
            // Act
            var result = await _service.DeleteTokenAsync(999);

            // Assert
            Assert.IsFalse(result);
        }

        [TestMethod]
        public async Task GetDataByTokenAsync_WhenTokenIsRevoked_ReturnsNull()
        {
            // Arrange
            _dbContext.Users.Add(new User
            {
                Id = 7,
                Email = "revoked@example.com",
                Password = "HashedPassword",
                Role = "User",
                IsActive = true
            });
            var token = CreateToken(userId: 7, tokenHash: "revoked-hash", isRevoked: true);
            await _tokenRepo.AddAsync(token);

            // Act
            var result = await _service.GetDataByTokenAsync("revoked-hash");

            // Assert
            Assert.IsNull(result);
        }

        [TestMethod]
        public async Task GetDataByTokenAsync_WhenAssociatedUserMissing_ReturnsNull()
        {
            // Arrange
            await _tokenRepo.AddAsync(CreateToken(userId: 404, tokenHash: "orphan-hash"));

            // Act
            var result = await _service.GetDataByTokenAsync("orphan-hash");

            // Assert
            Assert.IsNull(result);
        }

        [TestMethod]
        public async Task UpdateAsync_WhenTokenDoesNotExist_ReturnsFalse()
        {
            // Arrange
            var update = CreateToken(userId: 1, tokenHash: "missing-update");

            // Act
            var result = await _service.UpdateAsync(999, update);

            // Assert
            Assert.IsFalse(result);
        }

        #endregion

        private static RefreshToken CreateToken(int userId, string tokenHash, bool isRevoked = false)
        {
            return new RefreshToken
            {
                UserId = userId,
                TokenHash = tokenHash,
                CreatedAt = DateTime.UtcNow,
                ExpiredAt = DateTime.UtcNow.AddDays(7),
                IsRevoked = isRevoked
            };
        }
    }
}
