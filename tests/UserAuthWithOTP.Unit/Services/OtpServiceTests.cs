using System.Security.Cryptography;
using System.Text;
using Moq;
using UserAuth.Api.Entities;
using UserAuth.Api.Services;
using UserAuthWithOTP.Unit.Common;

namespace UserAuthWithOTP.Unit.Services
{
    [TestClass]
    public class OtpServiceTests : OtpServiceTestBase
    {
        #region Positive Path

        [TestMethod]
        public async Task GenerateAndSendOtpAsync_WhenValid_ReturnTrueAndSendsEmail()
        {
            // Arrange
            const string email = "user@example.com";

            // Act
            var result = await _otpService.GenerateAndSendOtpAsync(email);

            // Assert
            Assert.IsTrue(result);
            _emailServiceMock.Verify(
                e => e.SendEmailAsync(
                    email,
                    "Your OTP Code",
                    It.Is<string>(body => body.Contains("Your OTP is:") && body.Contains("5 minutes"))),
                Times.Once);

            var storedOtp = await _otpVerificationRepository.GetByEmailAsync(email);
            Assert.IsNotNull(storedOtp);
            Assert.AreEqual(email, storedOtp.Email);
            Assert.IsFalse(storedOtp.IsUsed);
            Assert.IsTrue(storedOtp.ExpiryTime > DateTime.UtcNow);
        }

        [TestMethod]
        public async Task GenerateAndSendOtpAsync_WhenEmailHasUppercaseAndWhitespace_NormalizesEmail()
        {
            // Arrange
            const string rawEmail = "  User.Test@Example.COM  ";
            const string normalizedEmail = "user.test@example.com";

            // Act
            var result = await _otpService.GenerateAndSendOtpAsync(rawEmail);

            // Assert
            Assert.IsTrue(result);
            _emailServiceMock.Verify(
                e => e.SendEmailAsync(normalizedEmail, It.IsAny<string>(), It.IsAny<string>()),
                Times.Once);

            var storedOtp = await _otpVerificationRepository.GetByEmailAsync(normalizedEmail);
            Assert.IsNotNull(storedOtp);
            Assert.AreEqual(normalizedEmail, storedOtp.Email);
        }

        [TestMethod]
        public async Task GenerateAndSendOtpAsync_WhenCalledTwice_RevokesPreviousOtp()
        {
            // Arrange
            const string email = "rotate@example.com";

            // Act
            var firstResult = await _otpService.GenerateAndSendOtpAsync(email);
            var firstOtp = await _otpVerificationRepository.GetByEmailAsync(email);
            var secondResult = await _otpService.GenerateAndSendOtpAsync(email);

            // Assert
            Assert.IsTrue(firstResult);
            Assert.IsTrue(secondResult);
            Assert.IsNotNull(firstOtp);
            Assert.IsTrue(firstOtp.IsUsed);
            _emailServiceMock.Verify(
                e => e.SendEmailAsync(email, It.IsAny<string>(), It.IsAny<string>()),
                Times.Exactly(2));
        }

        [TestMethod]
        public async Task VerifyOtpAsync_WhenValid_ReturnTrueAndMarksOtpUsed()
        {
            // Arrange
            const string email = "verify@example.com";
            const string otpCode = "123456";
            var otp = new OtpVerification
            {
                Email = email,
                ExpiryTime = DateTime.UtcNow.AddMinutes(5),
                IsUsed = false,
                OtpCode = HashOtp(otpCode),
                CreatedAt = DateTime.UtcNow
            };

            await _otpVerificationRepository.AddAsync(otp);

            // Act
            var result = await _otpService.VerifyOtpAsync(email, otpCode);

            // Assert
            Assert.IsTrue(result);
            var stored = await _otpVerificationRepository.GetByIdAsync(otp.Id);
            Assert.IsNotNull(stored);
            Assert.IsTrue(stored.IsUsed);
        }

        [TestMethod]
        public void HashOtp_WhenCalledMultipleTimesWithSameInput_ReturnsConsistentSha256Base64()
        {
            // Arrange
            var otpService = (OtpService)_otpService;
            const string otpCode = "654321";

            // Act
            var firstHash = otpService.HashOtp(otpCode);
            var secondHash = otpService.HashOtp(otpCode);

            // Assert
            Assert.AreEqual(HashOtp(otpCode), firstHash);
            Assert.AreEqual(firstHash, secondHash);
            Assert.AreNotEqual(otpCode, firstHash);
        }

        #endregion

        #region Negative Path

        [TestMethod]
        public async Task GenerateAndSendOtpAsync_WhenManyOtpSent_ReturnFalseAndStopsSendingEmail()
        {
            // Arrange
            const string email = "ratelimit@example.com";

            for (int i = 1; i <= 5; i++)
            {
                var sent = await _otpService.GenerateAndSendOtpAsync(email);
                Assert.IsTrue(sent, $"Attempt {i} should succeed.");
            }

            // Act
            var result = await _otpService.GenerateAndSendOtpAsync(email);

            // Assert
            Assert.IsFalse(result);
            _emailServiceMock.Verify(
                e => e.SendEmailAsync(email, It.IsAny<string>(), It.IsAny<string>()),
                Times.Exactly(5));
        }

        [TestMethod]
        public async Task VerifyOtpAsync_WhenInvalidOtp_ReturnFalse()
        {
            // Arrange
            const string email = "missing@example.com";
            const string otpCode = "999999";

            // Act
            var result = await _otpService.VerifyOtpAsync(email, otpCode);

            // Assert
            Assert.IsFalse(result);
        }

        [TestMethod]
        public async Task VerifyOtpAsync_WhenOtpExpired_ReturnFalse()
        {
            // Arrange
            const string email = "expired@example.com";
            const string otpCode = "112233";
            await _otpVerificationRepository.AddAsync(new OtpVerification
            {
                Email = email,
                OtpCode = HashOtp(otpCode),
                IsUsed = false,
                ExpiryTime = DateTime.UtcNow.AddMinutes(-1),
                CreatedAt = DateTime.UtcNow.AddMinutes(-6)
            });

            // Act
            var result = await _otpService.VerifyOtpAsync(email, otpCode);

            // Assert
            Assert.IsFalse(result);
        }

        [TestMethod]
        public async Task VerifyOtpAsync_WhenOtpAlreadyUsed_ReturnFalse()
        {
            // Arrange
            const string email = "used@example.com";
            const string otpCode = "445566";
            await _otpVerificationRepository.AddAsync(new OtpVerification
            {
                Email = email,
                OtpCode = HashOtp(otpCode),
                IsUsed = true,
                ExpiryTime = DateTime.UtcNow.AddMinutes(5),
                CreatedAt = DateTime.UtcNow
            });

            // Act
            var result = await _otpService.VerifyOtpAsync(email, otpCode);

            // Assert
            Assert.IsFalse(result);
        }

        #endregion

        private static string HashOtp(string otp)
        {
            using var sha256 = SHA256.Create();
            var bytes = Encoding.UTF8.GetBytes(otp);
            var hash = sha256.ComputeHash(bytes);
            return Convert.ToBase64String(hash);
        }
    }
}
