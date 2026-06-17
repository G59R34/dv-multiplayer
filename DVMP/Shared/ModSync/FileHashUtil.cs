using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace DVMP.Shared.ModSync;

public static class FileHashUtil
{
    public static string ComputeSha256(string filePath)
    {
        using var sha = SHA256.Create();
        using FileStream stream = File.OpenRead(filePath);
        byte[] hash = sha.ComputeHash(stream);
        return ToHex(hash);
    }

    public static string ComputeSha256(Stream stream)
    {
        using var sha = SHA256.Create();
        byte[] hash = sha.ComputeHash(stream);
        return ToHex(hash);
    }

    private static string ToHex(byte[] bytes)
    {
        var sb = new StringBuilder(bytes.Length * 2);
        foreach (byte b in bytes)
            sb.Append(b.ToString("x2"));
        return sb.ToString();
    }
}
