namespace CodexVault;

// Pin the public repository and release verification key together at build time.
// SHA-256 of DER SubjectPublicKeyInfo: 3F48EFD75B70C3D8BCA6A536954229E7992DF6E887451AC5925AB9EC5AF920DA
public static class ReleaseSource
{
    public const string Repository="eveing-stack/EVEING-CodexBackup";
    public const long RepositoryId=1502391552;
    public const string Website="https://github.com/"+Repository;
    public const string LatestPage=Website+"/releases/latest";
    public const string PublicKey="MIICIjANBgkqhkiG9w0BAQEFAAOCAg8AMIICCgKCAgEAxRG9Lm0mRFQf8h2cHfZo2Gx8OEf01Qz8U7lqB4Y3jeiYIDymFctmDLVgNiRHcXZFRzGeH5DGmug42G24TYS/dLvE//KOgM7Qf03hGXvE539FMuA43wPd/7tRlyr1yLaOTdR6x6jtCRSMmfKy+HWBiNG4tQTdRMnU685rzzDLILIGf9Y5Pyjzgv3o90usyYIwdoVW7uSfGDRDQCz7ZK+W5Y4gdtEtYRdQW5IqCkBb3rFRmeO1uSozWLCqXm6GbV4OEGvNy+3Vw6TjrBvqf+I3rrD90w9faSS503psLIlMjeRMdnDN/TFyX8TX9nnTp0RycwfEdIl+kytrUEOd2eXldTHA2ZKTlbvKJwlCfSO8VFsFN7KlTOjNt8jrbekMgMqlX3md/Plrn1HeLvYbCuHqWCuz6CGNLzjTthVKePp5L7ckDVXduW/2I08mkR35UWBgnu1YgUKk0Pt0cQuf8HCG3hDw1oh+fdnrlnylhr5WGEDSKwc5Lg6/3WliaeSxC8/StI/PnyoVqkgTpbyX+ZDraDF4V0BsjtXDnQQkixMXH3EqW9swJahIffjuhX6mXm/D0qP/QcqUAnhFJHqCyTFfYvWQs6Ry6XQE2MB84EXEyrxK++x/8/Afg2TlbHl1khb49XLrGR9uKxaqzhxFYTI7PXLMX+KJTyh5c52lyJqiX8kCAwEAAQ==";
}
