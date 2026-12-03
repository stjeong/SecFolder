using System.Security.Cryptography;
using System.Text;

namespace SecFolder;

/// <summary>
/// 보안 파일 형식: Header + Base64(DPAPI(평문 바이트)).
/// </summary>
internal static class SecureFile
{
    public const string Header = "{05856347-7325-4F42-B30F-ACD28D185801}";

    private static readonly byte[] HeaderBytes = Encoding.ASCII.GetBytes(Header);
    private static readonly byte[] Entropy = { 0xbc, 0xc9, 0xa3, 0x53, 0xb2, 0x36 };

    public static int HeaderLength => HeaderBytes.Length;

    public static bool HasHeader(ReadOnlySpan<byte> data) => data.StartsWith(HeaderBytes);

    /// <summary>평문 바이트를 암호화해 저장할 파일 내용(헤더 포함)을 만든다.</summary>
    public static byte[] Encrypt(byte[] plain)
    {
        byte[] cipher = ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser);
        return Encoding.ASCII.GetBytes(Header + Convert.ToBase64String(cipher));
    }

    /// <summary>파일 내용(헤더 포함)을 복호화해 평문 바이트를 돌려준다.</summary>
    public static byte[] Decrypt(byte[] fileContent)
    {
        if (!HasHeader(fileContent))
            throw new InvalidDataException("보안 파일 형식이 아닙니다.");

        string base64 = Encoding.ASCII.GetString(fileContent, HeaderBytes.Length, fileContent.Length - HeaderBytes.Length).Trim();
        byte[] cipher = Convert.FromBase64String(base64);
        return ProtectedData.Unprotect(cipher, Entropy, DataProtectionScope.CurrentUser);
    }
}
