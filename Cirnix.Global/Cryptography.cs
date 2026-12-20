using System;
using System.Security.Cryptography;
using System.Text;

namespace Cirnix.Global
{
    public static class Cryptography
    {
        private static readonly char[] HexChars = "0123456789abcdef".ToCharArray();

        [ThreadStatic] private static MD5 _md5;
        [ThreadStatic] private static SHA256 _sha256;
        [ThreadStatic] private static SHA384 _sha384;
        [ThreadStatic] private static SHA512 _sha512;

        private static string HashToString(byte[] hash)
        {
            char[] chars = new char[hash.Length * 2];
            int j = 0;
            for (int i = 0; i < hash.Length; i++)
            {
                byte b = hash[i];
                chars[j++] = HexChars[b >> 4];
                chars[j++] = HexChars[b & 0x0F];
            }
            return new string(chars);
        }

        public static string HashToMD5(string data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            MD5 md5 = _md5 ?? (_md5 = new MD5CryptoServiceProvider());
            return HashToString(md5.ComputeHash(Encoding.UTF8.GetBytes(data)));
        }

        public static string HashToSHA256(string data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            SHA256 sha = _sha256 ?? (_sha256 = new SHA256Managed());
            return HashToString(sha.ComputeHash(Encoding.UTF8.GetBytes(data)));
        }

        public static string HashToSHA384(string data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            SHA384 sha = _sha384 ?? (_sha384 = new SHA384Managed());
            return HashToString(sha.ComputeHash(Encoding.UTF8.GetBytes(data)));
        }

        public static string HashToSHA512(string data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            SHA512 sha = _sha512 ?? (_sha512 = new SHA512Managed());
            return HashToString(sha.ComputeHash(Encoding.UTF8.GetBytes(data)));
        }
    }
}
