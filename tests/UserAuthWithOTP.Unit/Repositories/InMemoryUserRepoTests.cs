using UserAuth.Api.Data;
using UserAuth.Api.Entities;
using UserAuth.Api.Repository.InMemory;

namespace UserAuthWithOTP.Unit.Repositories
{
    [TestClass]
    public class InMemoryUserRepoTests
    {
        private InMemoryDbContext _dbContext = null!;
        private InMemoryUserRepo _repository = null!;

        [TestInitialize]
        public void TestInit()
        {
            _dbContext = new InMemoryDbContext();
            _repository = new InMemoryUserRepo(_dbContext);
        }

        #region Positive Path

        [TestMethod]
        public async Task AddAsync_WhenCalledMultipleTimes_AssignsIncrementingIds()
        {
            // Arrange
            var firstUser = CreateUser("first@example.com");
            var secondUser = CreateUser("second@example.com");

            // Act
            var firstId = await _repository.AddAsync(firstUser);
            var secondId = await _repository.AddAsync(secondUser);

            // Assert
            Assert.AreEqual(1, firstId);
            Assert.AreEqual(2, secondId);
            Assert.AreEqual(firstId, firstUser.Id);
            Assert.AreEqual(secondId, secondUser.Id);
        }

        [TestMethod]
        public async Task GetByIdAsync_WhenActiveUserExists_ReturnsUser()
        {
            // Arrange
            var user = CreateUser("active@example.com", isActive: true);
            var id = await _repository.AddAsync(user);

            // Act
            var result = await _repository.GetByIdAsync(id);

            // Assert
            Assert.IsNotNull(result);
            Assert.AreEqual("active@example.com", result.Email);
        }

        [TestMethod]
        public async Task GetByEmailAsync_WhenActiveUserExists_ReturnsUser()
        {
            // Arrange
            var user = CreateUser("lookup@example.com", isActive: true);
            await _repository.AddAsync(user);

            // Act
            var result = await _repository.GetByEmailAsync("lookup@example.com");

            // Assert
            Assert.IsNotNull(result);
            Assert.AreEqual(user.Id, result.Id);
        }

        [TestMethod]
        public async Task GetAllAsync_WhenUsersExist_ReturnsSnapshotOfAllUsers()
        {
            // Arrange
            await _repository.AddAsync(CreateUser("one@example.com"));
            await _repository.AddAsync(CreateUser("two@example.com"));

            // Act
            var users = (await _repository.GetAllAsync()).ToList();

            // Assert
            Assert.HasCount(2, users);
            CollectionAssert.AreEquivalent(
                new[] { "one@example.com", "two@example.com" },
                users.Select(u => u.Email).ToList());
        }

        [TestMethod]
        public async Task UpdateAsync_WhenActiveUserExists_UpdatesMutableFieldsAndReturnsTrue()
        {
            // Arrange
            var user = CreateUser("update@example.com", role: "User", isVerified: false);
            var id = await _repository.AddAsync(user);
            var updated = new User
            {
                Id = id,
                Email = "updated@example.com",
                Password = user.Password,
                Role = "Admin",
                IsActive = true,
                IsVerified = true
            };

            // Act
            var result = await _repository.UpdateAsync(updated);

            // Assert
            Assert.IsTrue(result);
            var stored = await _repository.GetByIdAsync(id);
            Assert.IsNotNull(stored);
            Assert.AreEqual("updated@example.com", stored.Email);
            Assert.AreEqual("Admin", stored.Role);
            Assert.IsTrue(stored.IsVerified);
        }

        [TestMethod]
        public async Task DeleteAsync_WhenUserExists_RemovesUserAndReturnsTrue()
        {
            // Arrange
            var id = await _repository.AddAsync(CreateUser("delete@example.com"));

            // Act
            var result = await _repository.DeleteAsync(id);

            // Assert
            Assert.IsTrue(result);
            Assert.IsNull(await _repository.GetByIdAsync(id));
        }

        #endregion

        #region Negative Path

        [TestMethod]
        public async Task GetByIdAsync_WhenUserDoesNotExist_ReturnsNullTaskWithoutThrowing()
        {
            // Act
            var result = await _repository.GetByIdAsync(999);

            // Assert
            Assert.IsNull(result);
        }

        [TestMethod]
        public async Task GetByIdAsync_WhenUserIsInactive_ReturnsNull()
        {
            // Arrange
            var id = await _repository.AddAsync(CreateUser("inactive@example.com", isActive: false));

            // Act
            var result = await _repository.GetByIdAsync(id);

            // Assert
            Assert.IsNull(result);
        }

        [TestMethod]
        public async Task GetByEmailAsync_WhenUserIsInactive_ReturnsNull()
        {
            // Arrange
            await _repository.AddAsync(CreateUser("inactive-email@example.com", isActive: false));

            // Act
            var result = await _repository.GetByEmailAsync("inactive-email@example.com");

            // Assert
            Assert.IsNull(result);
        }

        [TestMethod]
        [DataRow(0)]
        [DataRow(-5)]
        [DataRow(999)]
        public async Task UpdateAsync_WhenIdIsInvalidOrMissing_ReturnsFalse(int id)
        {
            // Arrange
            var user = CreateUser("missing-update@example.com");
            user.Id = id;

            // Act
            var result = await _repository.UpdateAsync(user);

            // Assert
            Assert.IsFalse(result);
        }

        [TestMethod]
        public async Task UpdateAsync_WhenUserIsInactive_ReturnsFalse()
        {
            // Arrange
            var id = await _repository.AddAsync(CreateUser("inactive-update@example.com", isActive: false));
            var update = CreateUser("inactive-update@example.com", isActive: true);
            update.Id = id;

            // Act
            var result = await _repository.UpdateAsync(update);

            // Assert
            Assert.IsFalse(result);
        }

        [TestMethod]
        public async Task DeleteAsync_WhenUserDoesNotExist_ReturnsFalse()
        {
            // Act
            var result = await _repository.DeleteAsync(404);

            // Assert
            Assert.IsFalse(result);
        }

        #endregion

        private static User CreateUser(
            string email,
            string role = "User",
            bool isActive = true,
            bool isVerified = true)
        {
            return new User
            {
                Email = email,
                Password = "HashedPassword123!",
                Role = role,
                IsActive = isActive,
                IsVerified = isVerified,
                CreateAt = DateTime.UtcNow
            };
        }
    }
}
