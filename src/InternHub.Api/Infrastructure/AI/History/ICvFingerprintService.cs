namespace InternHub.Api.Infrastructure.AI.History;

public interface ICvFingerprintService
{
    int CurrentKeyVersion { get; }

    CvFingerprint CreateFingerprint(string cvContent);

    CvFingerprint CreateFingerprint(string cvContent, int keyVersion);
}
