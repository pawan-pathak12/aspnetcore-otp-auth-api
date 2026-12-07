using System.Security.Cryptography;
using System.Text;
using UserAuth.Api.Data;
using UserAuth.Api.Entities;
using UserAuth.Api.Repository.InMemory;

namespace UserAuthWithOTP.Unit.Repositories
{
    [TestClass]
    public class InMemoryRefreshTokenRepoTests
    {
        private InMemoryDbContext _dbContext = null!;
        private InMemoryRefreshTokenRepo _repository = null!;

        [TestInitialize]
        public void TestInit()
        {
            _dbContext = new InMemoryDbContext();
            _repository = new InMemoryRefreshTokenRepo(_dbContext);
        }

        #region Positive Path

        [TestMethod]
        public async Task AddAsync_WhenAddingMultipleTokens_AssignsSequentialIds()
        {
            // Arrange
            var first = CreateToken(userId: 1, tokenHash: "hash-1");
            var second = CreateToken(userId: 1, tokenHash: "hash-2");

            // Act
            var firstId = await _repository.AddAsync(first);
            var secondId = await _repository.AddAsync(second);

            // Assert
            Assert.AreEqual(1, firstId);
            Assert.AreEqual(2, secondId);
        }

        [TestMethod]
        public async Task GetByIdAsync_WhenTokenExists_ReturnsMatchingToken()
        {
            // Arrange
            var token = CreateToken(userId: 5, tokenHash: "hash-by-id");
            var id = await _repository.AddAsync(token);

            // Act
            var result = await _repository.GetByIdAsync(id);

            // Assert
            Assert.IsNotNull(result);
            Assert.AreEqual("hash-by-id", result.TokenHash);
            Assert.AreEqual(5, result.UserId);
        }

        [TestMethod]
        public async Task GetByTokenAsync_WhenTokenExists_ReturnsToken()
        {
            // Arrange
            var token = CreateToken(userId: 3, tokenHash: "exact-token-hash");
            await _repository.AddAsync(token);

            // Act
            var result = await _repository.GetByTokenAsync("exact-token-hash");

            // Assert
            Assert.IsNotNull(result);
            Assert.AreEqual(token.Id, result.Id);
        }

        [TestMethod]
        public async Task GetAllByUserIdAsync_WhenCalled_ReturnsOnlyRequestedUsersTokens()
        {
            // Arrange
            await _repository.AddAsync(CreateToken(userId: 1, tokenHash: "u1-t1"));
            await _repository.AddAsync(CreateToken(userId: 1, tokenHash: "u1-t2"));
            await _repository.AddAsync(CreateToken(userId: 2, tokenHash: "u2-t1"));

            // Act
            var result = (await _repository.GetAllByUserIdAsync(1)).ToList();

            // Assert
            Assert.HasCount(2, result);
            CollectionAssert.AreEquivalent(
                new[] { "u1-t1", "u1-t2" },
                result.Select(t => t.TokenHash).ToList());
        }

        [TestMethod]
        public async Task RevokeAsync_WhenTokenExists_SetsRevokedFlagAndTimestamp()
        {
            // Arrange
            var id = await _repository.AddAsync(CreateToken(userId: 1, tokenHash: "to-revoke"));
            var beforeRevoke = DateTime.UtcNow;

            // Act
            var result = await _repository.RevokeAsync(id);

            // Assert
            Assert.IsTrue(result);
            var stored = await _repository.GetByIdAsync(id);
            Assert.IsNotNull(stored);
            Assert.IsTrue(stored.IsRevoked);
            Assert.IsNotNull(stored.RevokedAt);
            Assert.IsTrue(stored.RevokedAt >= beforeRevoke);
        }

        [TestMethod]
        public async Task UpdateAsync_WhenTokenExists_UpdatesFieldsAndHashesTokenValue()
        {
            // Arrange
            var id = await _repository.AddAsync(CreateToken(userId: 1, tokenHash: "old-hash"));
            var newExpiry = DateTime.UtcNow.AddDays(10);
            var expectedHash = ComputeSha256Base64("new-raw-token");
            var updated = new RefreshToken
            {
                Id = id,
                UserId = 2,
                TokenHash = "new-raw-token",
                IsRevoked = true,
                RevokedAt = DateTime.UtcNow,
                ExpiredAt = newExpiry
            };

            // Act
            var result = await _repository.UpdateAsync(id, updated);

            // Assert
            Assert.IsTrue(result);
            var stored = await _repository.GetByIdAsync(id);
            Assert.IsNotNull(stored);
            Assert.AreEqual(expectedHash, stored.TokenHash);
            Assert.AreEqual(2, stored.UserId);
            Assert.IsTrue(stored.IsRevoked);
            Assert.AreEqual(newExpiry, stored.ExpiredAt);
        }

        [TestMethod]
        public async Task DeleteAsync_WhenTokenExists_RemovesToken()
        {
            // Arrange
            var id = await _repository.AddAsync(CreateToken(userId: 1, tokenHash: "to-delete"));

            // Act
            var result = await _repository.DeleteAsync(id);

            // Assert
            Assert.IsTrue(result);
            Assert.IsNull(await _repository.GetByIdAsync(id));
        }

        [TestMethod]
        public async Task GetDataByTokenAsync_WhenActiveTokenAndUserExist_PopulatesUserNavigation()
        {
            // Arrange
            var user = new User
            {
                Id = 77,
                Email = "linked@example.com",
                Password = "HashedPassword",
                Role = "User",
                IsActive = true
            };
            _dbContext.Users.Add(user);
            await _repository.AddAsync(CreateToken(userId: 77, tokenHash: "active-linked"));

            // Act
            var result = await _repository.GetDataByTokenAsync("active-linked");

            // Assert
            Assert.IsNotNull(result);
            Assert.IsNotNull(result.User);
            Assert.AreEqual("linked@example.com", result.User.Email);
        }

        #endregion

        #region Negative Path

        [TestMethod]
        public async Task RevokeAsync_WhenTokenDoesNotExist_ReturnsFalse()
        {
            // Act
            var result = await _repository.RevokeAsync(999);

            // Assert
            Assert.IsFalse(result);
        }

        [TestMethod]
        public async Task UpdateAsync_WhenTokenDoesNotExist_ReturnsFalse()
        {
            // Act
            var result = await _repository.UpdateAsync(999, CreateToken(userId: 1, tokenHash: "missing"));

            // Assert
            Assert.IsFalse(result);
        }

        [TestMethod]
        public async Task DeleteAsync_WhenTokenDoesNotExist_ReturnsFalse()
        {
            // Act
            var result = await _repository.DeleteAsync(999);

            // Assert
            Assert.IsFalse(result);
        }

        [TestMethod]
        public async Task GetDataByTokenAsync_WhenTokenIsRevoked_ReturnsNull()
        {
            // Arrange
            _dbContext.Users.Add(new User
            {
                Id = 8,
                Email = "revoked-user@example.com",
                Password = "HashedPassword",
                Role = "User",
                IsActive = true
            });
            await _repository.AddAsync(CreateToken(userId: 8, tokenHash: "revoked-tok", isRevoked: true));

            // Act
            var result = await _repository.GetDataByTokenAsync("revoked-tok");

            // Assert
            Assert.IsNull(result);
        }

        [TestMethod]
        public async Task GetDataByTokenAsync_WhenUserDoesNotExist_ReturnsNull()
        {
            // Arrange
            await _repository.AddAsync(CreateToken(userId: 999, tokenHash: "orphan-tok"));

            // Act
            var result = await _repository.GetDataByTokenAsync("orphan-tok");

            // Assert
            Assert.IsNull(result);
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

        private static string ComputeSha256Base64(string value)
        {
            using var sha256 = SHA256.Create();
            return Convert.ToBase64String(sha256.ComputeHash(Encoding.UTF8.GetBytes(value)));
        }
    }
}
