using UserAuth.Api.Data;
using UserAuth.Api.Entities;
using UserAuth.Api.Repository.InMemory;

namespace UserAuthWithOTP.Unit.Repositories
{
    [TestClass]
    public class InMemoryOtpVerificationRepoTests
    {
        private InMemoryOtpVerificationRepository _repository = null!;

        [TestInitialize]
        public void TestInit()
        {
            _repository = new InMemoryOtpVerificationRepository(new InMemoryDbContext());
        }

        #region Positive Path

        [TestMethod]
        public async Task AddAsync_WhenExpiryNotSet_AssignsDefaultExpiryAndIncrementingId()
        {
            // Arrange
            var first = new OtpVerification { Email = "otp1@example.com", OtpCode = "hash1" };
            var second = new OtpVerification { Email = "otp2@example.com", OtpCode = "hash2" };
            var beforeAdd = DateTime.UtcNow;

            // Act
            await _repository.AddAsync(first);
            await _repository.AddAsync(second);

            // Assert
            Assert.AreEqual(1, first.Id);
            Assert.AreEqual(2, second.Id);
            Assert.IsTrue(first.ExpiryTime >= beforeAdd.AddMinutes(9));
            Assert.IsTrue(first.CreatedAt >= beforeAdd);
        }

        [TestMethod]
        public async Task AnyActiveOtpForEmailAsync_WhenActiveOtpExists_MatchesCaseInsensitively()
        {
            // Arrange
            await _repository.AddAsync(CreateOtp("ActiveUser@Example.com", "hash-active"));

            // Act
            var result = await _repository.AnyActiveOtpForEmailAsync("activeuser@example.com");

            // Assert
            Assert.IsTrue(result);
        }

        [TestMethod]
        public async Task CountNumberOfOtpAsync_WhenMultipleOtpsExistToday_ReturnsMatchingEmailCount()
        {
            // Arrange
            await _repository.AddAsync(CreateOtp("count@example.com", "h1"));
            await _repository.AddAsync(CreateOtp("COUNT@example.com", "h2"));
            await _repository.AddAsync(CreateOtp("other@example.com", "h3"));

            // Act
            var count = await _repository.CountNumberOfOtpAsync("count@example.com", DateTime.UtcNow.AddMinutes(-15));

            // Assert
            Assert.AreEqual(2, count);
        }

        [TestMethod]
        public async Task VerifyOtpAsync_WhenCodeMatchesUnusedUnexpiredOtp_ReturnsOtp()
        {
            // Arrange
            var otp = CreateOtp("verify@example.com", "valid-hash");
            await _repository.AddAsync(otp);

            // Act
            var result = await _repository.VerifyOtpAsync("verify@example.com", "valid-hash");

            // Assert
            Assert.IsNotNull(result);
            Assert.AreEqual(otp.Id, result.Id);
        }

        [TestMethod]
        public async Task MarkAsUsedAsync_WhenActiveMatchingOtpExists_SetsIsUsedTrue()
        {
            // Arrange
            var otp = CreateOtp("mark@example.com", "mark-hash");
            await _repository.AddAsync(otp);

            // Act
            await _repository.MarkAsUsedAsync("MARK@EXAMPLE.COM", "mark-hash");

            // Assert
            var stored = await _repository.GetByIdAsync(otp.Id);
            Assert.IsNotNull(stored);
            Assert.IsTrue(stored.IsUsed);
        }

        [TestMethod]
        public async Task RevokePreviousOtpsAsync_WhenActiveOtpsExist_MarksAllUsedAndReturnsTrue()
        {
            // Arrange
            var first = CreateOtp("revoke@example.com", "h1");
            var second = CreateOtp("revoke@example.com", "h2");
            var otherUser = CreateOtp("other@example.com", "h3");
            await _repository.AddAsync(first);
            await _repository.AddAsync(second);
            await _repository.AddAsync(otherUser);

            // Act
            var result = await _repository.RevokePreviousOtpsAsync("revoke@example.com");

            // Assert
            Assert.IsTrue(result);
            Assert.IsTrue((await _repository.GetByIdAsync(first.Id))!.IsUsed);
            Assert.IsTrue((await _repository.GetByIdAsync(second.Id))!.IsUsed);
            Assert.IsFalse((await _repository.GetByIdAsync(otherUser.Id))!.IsUsed);
        }

        [TestMethod]
        public async Task DeleteAllForEmailAsync_WhenMultipleOtpsExist_DeletesOnlyMatchingEmail()
        {
            // Arrange
            await _repository.AddAsync(CreateOtp("bulk@example.com", "b1"));
            await _repository.AddAsync(CreateOtp("BULK@example.com", "b2"));
            var keeper = CreateOtp("keep@example.com", "k1");
            await _repository.AddAsync(keeper);

            // Act
            await _repository.DeleteAllForEmailAsync("bulk@example.com");

            // Assert
            Assert.IsNull(await _repository.GetByEmailAsync("bulk@example.com"));
            Assert.IsNotNull(await _repository.GetByIdAsync(keeper.Id));
        }

        [TestMethod]
        public async Task DeleteAsync_WhenOtpExists_RemovesRecord()
        {
            // Arrange
            var otp = CreateOtp("single-delete@example.com", "d1");
            await _repository.AddAsync(otp);

            // Act
            await _repository.DeleteAsync(otp.Id);

            // Assert
            Assert.IsNull(await _repository.GetByIdAsync(otp.Id));
        }

        [TestMethod]
        public async Task UpdateAsync_WhenOtpExists_UpdatesIsUsedState()
        {
            // Arrange
            var otp = CreateOtp("update-otp@example.com", "u1");
            await _repository.AddAsync(otp);

            // Act
            await _repository.UpdateAsync(new OtpVerification { Id = otp.Id, IsUsed = true });

            // Assert
            var stored = await _repository.GetByIdAsync(otp.Id);
            Assert.IsNotNull(stored);
            Assert.IsTrue(stored.IsUsed);
        }

        #endregion

        #region Negative Path

        [TestMethod]
        public async Task AnyActiveOtpForEmailAsync_WhenOnlyExpiredOrUsedOtpsExist_ReturnsFalse()
        {
            // Arrange
            await _repository.AddAsync(CreateOtp("stale@example.com", "expired", isUsed: false, expiryMinutes: -5));
            await _repository.AddAsync(CreateOtp("stale@example.com", "used", isUsed: true, expiryMinutes: 5));

            // Act
            var result = await _repository.AnyActiveOtpForEmailAsync("stale@example.com");

            // Assert
            Assert.IsFalse(result);
        }

        [TestMethod]
        public async Task VerifyOtpAsync_WhenExpiredOrUsedOrWrongCode_ReturnsNull()
        {
            // Arrange
            await _repository.AddAsync(CreateOtp("check@example.com", "expired", isUsed: false, expiryMinutes: -2));
            await _repository.AddAsync(CreateOtp("check@example.com", "used", isUsed: true, expiryMinutes: 5));
            await _repository.AddAsync(CreateOtp("check@example.com", "actual", isUsed: false, expiryMinutes: 5));

            // Act & Assert
            Assert.IsNull(await _repository.VerifyOtpAsync("check@example.com", "expired"));
            Assert.IsNull(await _repository.VerifyOtpAsync("check@example.com", "used"));
            Assert.IsNull(await _repository.VerifyOtpAsync("check@example.com", "wrong"));
        }

        [TestMethod]
        public async Task RevokePreviousOtpsAsync_WhenNoActiveOtpsExist_ReturnsFalse()
        {
            // Act
            var result = await _repository.RevokePreviousOtpsAsync("nobody@example.com");

            // Assert
            Assert.IsFalse(result);
        }

        [TestMethod]
        public async Task GetByEmailAsync_WhenOnlyUsedOtpExists_ReturnsNull()
        {
            // Arrange
            await _repository.AddAsync(CreateOtp("usedonly@example.com", "u1", isUsed: true));

            // Act
            var result = await _repository.GetByEmailAsync("usedonly@example.com");

            // Assert
            Assert.IsNull(result);
        }

        #endregion

        private static OtpVerification CreateOtp(
            string email,
            string otpCode,
            bool isUsed = false,
            int expiryMinutes = 5)
        {
            return new OtpVerification
            {
                Email = email,
                OtpCode = otpCode,
                IsUsed = isUsed,
                ExpiryTime = DateTime.UtcNow.AddMinutes(expiryMinutes),
                CreatedAt = DateTime.UtcNow
            };
        }
    }
}
