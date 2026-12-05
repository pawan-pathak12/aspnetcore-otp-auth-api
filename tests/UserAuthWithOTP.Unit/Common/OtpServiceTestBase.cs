using Microsoft.Extensions.Logging;
using Moq;
using UserAuth.Api.Data;
using UserAuth.Api.Interfaces.Service;
using UserAuth.Api.Repository.InMemory;
using UserAuth.Api.Services;

namespace UserAuthWithOTP.Unit.Common
{
    public abstract class OtpServiceTestBase
    {
        protected InMemoryOtpVerificationRepository _otpVerificationRepository = null!;
        protected InMemoryUserRepo _userRepo = null!;

        protected Mock<IEmailService> _emailServiceMock = null!;
        protected IEmailService _emailService = null!;
        protected Mock<ILogger<OtpService>> _otpLoggerMock = null!;

        protected IOtpService _otpService = null!;

        [TestInitialize]
        public void TestInit()
        {
            var dbContext = new InMemoryDbContext();

            _userRepo = new InMemoryUserRepo(dbContext);
            _otpVerificationRepository = new InMemoryOtpVerificationRepository(dbContext);

            _otpLoggerMock = new Mock<ILogger<OtpService>>();

            _emailServiceMock = new Mock<IEmailService>();
            _emailServiceMock
                .Setup(e => e.SendEmailAsync(
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<string>()))
                .Returns(Task.CompletedTask);

            _emailService = _emailServiceMock.Object;
            _otpService = new OtpService(
                _otpVerificationRepository,
                _emailService,
                _otpLoggerMock.Object,
                _userRepo);
        }
    }
}
