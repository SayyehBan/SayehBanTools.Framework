#nullable enable
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Org.BouncyCastle.Crypto.Engines;
using Org.BouncyCastle.Crypto.Modes;
using Org.BouncyCastle.Crypto.Parameters;
namespace SayehBanTools.Framework.Encryptor
{
    /// <summary>
    /// کلاس مدیریت رمزگذاری
    /// </summary>
    public static class StringEncryptor
    {
        private const int KeySize = 256; // اندازه کلید 256 بیت
        private const int KeySizeBytes = KeySize / 8; // 32 بایت برای AES-256
        private const int BlockSize = 128; // اندازه بلوک AES همیشه 128 بیت است
        private const int LegacyIvSizeBytes = BlockSize / 8; // 16 بایت برای IV نسخه‌های قدیمی
        private const int SaltSizeBytes = 16; // 128 بیت Salt تصادفی برای هر عملیات رمزنگاری
        private const int NonceSizeBytes = 12; // 96 بیت Nonce استاندارد برای AES-GCM
        private const int TagSizeBytes = 16; // 128 بیت تگ احراز اصالت (AEAD)
        private const int LegacyPbkdf2Iterations = 100_000;
        private const int ModernPbkdf2Iterations = 210_000; // مطابق توصیه OWASP برای PBKDF2-HMAC-SHA512

        private static ReadOnlySpan<byte> V2Magic => "SBE\x02"u8; // پیشوند شناسایی نسخه 2
        private const byte ModeWithoutIv = 0x01;
        private const byte ModeWithIv = 0x02;
        private const int V2HeaderSize = 4 + 1 + SaltSizeBytes + NonceSizeBytes; // 33 بایت
        private const int V2MinPayloadSize = V2HeaderSize + TagSizeBytes; // 49 بایت

        private static ReadOnlySpan<byte> HkdfInfoNoIv => "SayehBanTools.Framework.v2.NoIV"u8;
        private static ReadOnlySpan<byte> HkdfInfoWithIv => "SayehBanTools.Framework.v2.WithIV"u8;

        /// <summary>
        /// رمزگذاری امن رشته با AES-256-GCM بدون نیاز به IV ایستا (پیشنهادی برای استفاده جدید)
        /// </summary>
        /// <param name="plainText">متن ورودی</param>
        /// <param name="passPhrase">عبارت عبور</param>
        /// <returns>رشته رمزنگاری‌شده احراز هویت‌شده به‌صورت Base64</returns>
        public static Task<string> EncryptAsync(string plainText, string passPhrase)
            => RunAsTask(() =>
            {
                ValidateRequired(plainText, nameof(plainText));
                ValidateRequired(passPhrase, nameof(passPhrase));
                return EncryptV2Core(plainText, passPhrase, ivBytes: null);
            });

        /// <summary>
        /// رمزگذاری سازگار با داده‌های قدیمی AES-256-CBC؛ خروجی برای ورودی یکسان قطعی است.
        /// </summary>
        /// <param name="plainText">متن ورودی</param>
        /// <param name="initVector">وکتور اولیه (باید 16 بایت باشد)</param>
        /// <param name="passPhrase">عبارت عبور</param>
        /// <returns>رشته رمزنگاری‌شده سازگار با نسخه‌های قبل به‌صورت Base64</returns>
        public static Task<string> EncryptAsync(string plainText, string initVector, string passPhrase)
            => RunAsTask(() =>
            {
                ValidateRequired(plainText, nameof(plainText));
                ValidateRequired(initVector, nameof(initVector));
                ValidateRequired(passPhrase, nameof(passPhrase));

                byte[] ivBytes = GetValidIV(initVector);
                try
                {
                    return EncryptLegacyV1Core(plainText, ivBytes, passPhrase);
                }
                finally
                {
                    Array.Clear(ivBytes, 0, ivBytes.Length);
                }
            });

        /// <summary>
        /// رمزگشایی رشته رمزنگاری‌شده با متد مدرن (بدون IV)
        /// </summary>
        /// <param name="cipherText">رشته رمزنگاری‌شده (Base64)</param>
        /// <param name="passPhrase">عبارت عبور</param>
        /// <returns>رشته رمزگشایی‌شده</returns>
        public static Task<string> DecryptAsync(string cipherText, string passPhrase)
            => RunAsTask(() =>
            {
                ValidateRequired(cipherText, nameof(cipherText));
                ValidateRequired(passPhrase, nameof(passPhrase));

                byte[] cipherBytes = Convert.FromBase64String(cipherText);
                if (!HasV2Header(cipherBytes))
                    throw new CryptographicException("Invalid or legacy encrypted payload. Use the overload with initVector for legacy data.");

                return DecryptV2Core(cipherBytes, passPhrase, ivBytes: null);
            });

        /// <summary>
        /// رمزگشایی رشته (پشتیبانی از فرمت مدرن AES-256-GCM و سازگاری با داده‌های قدیمی AES-256-CBC)
        /// </summary>
        /// <param name="cipherText">رشته رمزنگاری‌شده (Base64)</param>
        /// <param name="initVector">وکتور اولیه</param>
        /// <param name="passPhrase">عبارت عبور</param>
        /// <returns>رشته رمزگشایی‌شده</returns>
        public static Task<string> DecryptAsync(string cipherText, string initVector, string passPhrase)
            => DecryptAsync(cipherText, initVector, passPhrase, allowLegacyFallback: true);

        /// <summary>
        /// رمزگشایی رشته با قابلیت غیرفعال‌سازی سازگاری با فرمت قدیمی (Strict Mode برای جلوگیری از حملات Downgrade)
        /// </summary>
        /// <param name="cipherText">رشته رمزنگاری‌شده (Base64)</param>
        /// <param name="initVector">وکتور اولیه</param>
        /// <param name="passPhrase">عبارت عبور</param>
        /// <param name="allowLegacyFallback">در صورت false بودن، فقط فرمت مدرن احراز هویت‌شده پذیرفته می‌شود</param>
        /// <returns>رشته رمزگشایی‌شده</returns>
        public static Task<string> DecryptAsync(string cipherText, string initVector, string passPhrase, bool allowLegacyFallback)
            => RunAsTask(() =>
            {
                ValidateRequired(cipherText, nameof(cipherText));
                ValidateRequired(initVector, nameof(initVector));
                ValidateRequired(passPhrase, nameof(passPhrase));

                byte[] ivBytes = GetValidIV(initVector);
                try
                {
                    byte[] cipherBytes = Convert.FromBase64String(cipherText);

                    if (HasV2Header(cipherBytes))
                        return DecryptV2Core(cipherBytes, passPhrase, ivBytes);

                    if (!allowLegacyFallback)
                        throw new CryptographicException("Legacy unauthenticated ciphertext is rejected in strict mode.");

                    return DecryptLegacyV1Core(cipherBytes, ivBytes, passPhrase);
                }
                finally
                {
                    Array.Clear(ivBytes, 0, ivBytes.Length);
                }
            });

        /// <summary>
        /// رمزگشایی رشته اتصال (فرمت مدرن بدون IV)
        /// </summary>
        /// <param name="plainText">رشته ورودی</param>
        /// <param name="passPhrase">عبارت عبور</param>
        /// <returns>رشته رمزگشایی‌شده</returns>
        public static async Task<string> DecryptConnectionStringAsync(string plainText, string passPhrase)
        {
            ValidateRequired(plainText, nameof(plainText));
            ValidateRequired(passPhrase, nameof(passPhrase));
            return await DecryptConnectionStringCoreAsync(plainText, cipher => DecryptAsync(cipher, passPhrase));
        }

        /// <summary>
        /// رمزگشایی رشته اتصال
        /// </summary>
        /// <param name="plainText">رشته ورودی</param>
        /// <param name="initVector">وکتور اولیه</param>
        /// <param name="passPhrase">عبارت عبور</param>
        /// <returns>رشته رمزگشایی‌شده</returns>
        public static async Task<string> DecryptConnectionStringAsync(string plainText, string initVector, string passPhrase)
        {
            ValidateRequired(plainText, nameof(plainText));
            ValidateRequired(initVector, nameof(initVector));
            ValidateRequired(passPhrase, nameof(passPhrase));
            return await DecryptConnectionStringCoreAsync(plainText, cipher => DecryptAsync(cipher, initVector, passPhrase));
        }

        /// <summary>
        /// بررسی می‌کند که آیا رشته رمزنگاری‌شده با فرمت مدرن و احراز هویت‌شده (v2) تولید شده است یا خیر
        /// </summary>
        /// <param name="cipherText">رشته رمزنگاری‌شده (Base64)</param>
        /// <returns>true اگر فرمت مدرن باشد، در غیر این صورت false</returns>
        public static bool IsModernEncryptedFormat(string cipherText)
        {
            if (string.IsNullOrWhiteSpace(cipherText))
                return false;

            try
            {
                byte[] cipherBytes = Convert.FromBase64String(cipherText);
                return HasV2Header(cipherBytes) && cipherBytes.Length >= V2MinPayloadSize;
            }
            catch (FormatException)
            {
                return false;
            }
        }

        private static async Task<string> DecryptConnectionStringCoreAsync(string plainText, Func<string, Task<string>> decryptFunc)
        {
            int separatorIndex = plainText.IndexOf("||", StringComparison.Ordinal);
            if (separatorIndex == -1)
            {
                return await decryptFunc(plainText);
            }

            string prefix = plainText.Substring(0, separatorIndex);
            string cipherText = plainText.Substring(separatorIndex + 2);

            try
            {
                string decrypted = await decryptFunc(cipherText);
                return prefix + decrypted;
            }
            catch (Exception ex)
            {
                Infrastructure.Diagnostics.PackageDiagnosticsBridge.ReportWarning(
                    "StringEncryptor.DecryptConnectionStringAsync",
                    "DECRYPT_WARNING",
                    "رمزگشایی رشته اتصال ناموفق بود و مقدار خالی برگردانده شد.",
                    ex);
                return string.Empty;
            }
        }

        private static Task<string> RunAsTask(Func<string> action)
        {
            try
            {
                return Task.FromResult(action());
            }
            catch (Exception ex)
            {
                return Task.FromException<string>(ex);
            }
        }

        private static void ValidateRequired(string value, string paramName)
        {
            if (string.IsNullOrEmpty(value))
                throw new ArgumentNullException(paramName);
        }

        private static string EncryptV2Core(string plainText, string passPhrase, byte[]? ivBytes)
        {
            byte[] plainBytes = Encoding.UTF8.GetBytes(plainText);
            Span<byte> aesKey = stackalloc byte[KeySizeBytes];

            try
            {
                byte[] output = new byte[V2HeaderSize + TagSizeBytes + plainBytes.Length];
                V2Magic.CopyTo(output.AsSpan(0, 4));
                output[4] = ivBytes is null ? ModeWithoutIv : ModeWithIv;

                Span<byte> salt = output.AsSpan(5, SaltSizeBytes);
                FillRandom(salt);

                Span<byte> nonce = output.AsSpan(5 + SaltSizeBytes, NonceSizeBytes);
                FillRandom(nonce);

                Span<byte> tag = output.AsSpan(V2HeaderSize, TagSizeBytes);
                Span<byte> cipherTextSpan = output.AsSpan(V2HeaderSize + TagSizeBytes, plainBytes.Length);

                DeriveV2Key(passPhrase, salt, ivBytes, aesKey);

                Span<byte> associatedData = stackalloc byte[V2HeaderSize + (ivBytes?.Length ?? 0)];
                BuildAssociatedData(output.AsSpan(0, V2HeaderSize), ivBytes, associatedData);

                byte[] encrypted = EncryptAesGcm(aesKey, nonce, plainBytes, associatedData);
                try
                {
                    encrypted.AsSpan(plainBytes.Length, TagSizeBytes).CopyTo(tag);
                    encrypted.AsSpan(0, plainBytes.Length).CopyTo(cipherTextSpan);
                }
                finally
                {
                    Array.Clear(encrypted, 0, encrypted.Length);
                }

                return Convert.ToBase64String(output);
            }
            finally
            {
                Array.Clear(plainBytes, 0, plainBytes.Length);
                aesKey.Clear();
            }
        }

        private static string DecryptV2Core(byte[] cipherBytes, string passPhrase, byte[]? ivBytes)
        {
            if (cipherBytes.Length < V2MinPayloadSize)
                throw new CryptographicException("Invalid encrypted payload length.");

            byte mode = cipherBytes[4];
            if (ivBytes is null && mode != ModeWithoutIv)
                throw new CryptographicException("This ciphertext requires an initVector for decryption.");
            if (ivBytes is not null && mode != ModeWithIv)
                throw new CryptographicException("This ciphertext was encrypted without an initVector.");

            ReadOnlySpan<byte> salt = cipherBytes.AsSpan(5, SaltSizeBytes);
            ReadOnlySpan<byte> nonce = cipherBytes.AsSpan(5 + SaltSizeBytes, NonceSizeBytes);
            ReadOnlySpan<byte> tag = cipherBytes.AsSpan(V2HeaderSize, TagSizeBytes);
            ReadOnlySpan<byte> cipherTextSpan = cipherBytes.AsSpan(V2HeaderSize + TagSizeBytes);

            byte[] plainBytes = new byte[cipherTextSpan.Length];
            Span<byte> aesKey = stackalloc byte[KeySizeBytes];

            try
            {
                DeriveV2Key(passPhrase, salt, ivBytes, aesKey);

                Span<byte> associatedData = stackalloc byte[V2HeaderSize + (ivBytes?.Length ?? 0)];
                BuildAssociatedData(cipherBytes.AsSpan(0, V2HeaderSize), ivBytes, associatedData);

                byte[] encrypted = new byte[cipherTextSpan.Length + TagSizeBytes];
                cipherTextSpan.CopyTo(encrypted);
                tag.CopyTo(encrypted.AsSpan(cipherTextSpan.Length));
                try
                {
                    DecryptAesGcm(aesKey, nonce, encrypted, associatedData, plainBytes);
                }
                finally
                {
                    Array.Clear(encrypted, 0, encrypted.Length);
                }

                return Encoding.UTF8.GetString(plainBytes);
            }
            finally
            {
                Array.Clear(plainBytes, 0, plainBytes.Length);
                aesKey.Clear();
            }
        }

        private static void BuildAssociatedData(ReadOnlySpan<byte> header, byte[]? ivBytes, Span<byte> destination)
        {
            header.CopyTo(destination);
            if (ivBytes is not null)
                ivBytes.CopyTo(destination.Slice(V2HeaderSize));
        }

        private static string DecryptLegacyV1Core(byte[] cipherBytes, byte[] ivBytes, string passPhrase)
        {
            byte[] keyBytes = DeriveLegacyKeyFromPassPhrase(passPhrase);
            try
            {
                using Aes aes = Aes.Create();
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = keyBytes;
                aes.IV = ivBytes;

                using ICryptoTransform decryptor = aes.CreateDecryptor(aes.Key, aes.IV);
                using MemoryStream ms = new MemoryStream(cipherBytes);
                using CryptoStream cs = new CryptoStream(ms, decryptor, CryptoStreamMode.Read);
                using StreamReader sr = new StreamReader(cs);
                return sr.ReadToEnd();
            }
            finally
            {
                Array.Clear(keyBytes, 0, keyBytes.Length);
            }
        }

        private static string EncryptLegacyV1Core(string plainText, byte[] ivBytes, string passPhrase)
        {
            byte[] keyBytes = DeriveLegacyKeyFromPassPhrase(passPhrase);
            byte[] plainBytes = Encoding.UTF8.GetBytes(plainText);
            try
            {
                using Aes aes = Aes.Create();
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = keyBytes;
                aes.IV = ivBytes;

                using ICryptoTransform encryptor = aes.CreateEncryptor();
                byte[] cipherBytes = encryptor.TransformFinalBlock(plainBytes, 0, plainBytes.Length);
                try
                {
                    return Convert.ToBase64String(cipherBytes);
                }
                finally
                {
                    Array.Clear(cipherBytes, 0, cipherBytes.Length);
                }
            }
            finally
            {
                Array.Clear(keyBytes, 0, keyBytes.Length);
                Array.Clear(plainBytes, 0, plainBytes.Length);
            }
        }

        private static bool HasV2Header(byte[] cipherBytes)
            => cipherBytes.Length >= 4 && cipherBytes.AsSpan(0, 4).SequenceEqual(V2Magic);

        /// <summary>
        /// تولید IV معتبر از رشته ورودی
        /// </summary>
        private static byte[] GetValidIV(string initVector)
        {
            if (string.IsNullOrEmpty(initVector))
                throw new ArgumentNullException(nameof(initVector));

            byte[] ivBytes = Encoding.UTF8.GetBytes(initVector);
            if (ivBytes.Length != LegacyIvSizeBytes)
                throw new ArgumentException("IV must be exactly 16 bytes for AES.", nameof(initVector));

            return ivBytes;
        }

        /// <summary>
        /// اشتقاق کلید مدرن با PBKDF2-HMAC-SHA512 همراه با Salt تصادفی و HKDF-SHA512 برای جداسازی دامنه
        /// </summary>
        private static void DeriveV2Key(string passPhrase, ReadOnlySpan<byte> salt, byte[]? ivBytes, Span<byte> destinationKey)
        {
            byte[] passBytes = Encoding.UTF8.GetBytes(passPhrase);
            Span<byte> masterKey = stackalloc byte[KeySizeBytes];

            try
            {
                byte[] derivedKey = Pbkdf2(passBytes, salt.ToArray(), ModernPbkdf2Iterations, HashAlgorithmName.SHA512, KeySizeBytes);
                derivedKey.AsSpan().CopyTo(masterKey);
                Array.Clear(derivedKey, 0, derivedKey.Length);

                ReadOnlySpan<byte> hkdfSalt = ivBytes is null ? ReadOnlySpan<byte>.Empty : ivBytes;
                ReadOnlySpan<byte> hkdfInfo = ivBytes is null ? HkdfInfoNoIv : HkdfInfoWithIv;

                DeriveHkdfSha512(masterKey, hkdfSalt, hkdfInfo, destinationKey);
            }
            finally
            {
                Array.Clear(passBytes, 0, passBytes.Length);
                masterKey.Clear();
            }
        }

        /// <summary>
        /// تولید کلید قدیمی از عبارت عبور با PBKDF2 (صرفاً جهت پشتیبانی از رمزگشایی داده‌های قدیمی)
        /// </summary>
        private static byte[] DeriveLegacyKeyFromPassPhrase(string passPhrase)
        {
            byte[] passBytes = Encoding.UTF8.GetBytes(passPhrase);
            try
            {
                return Pbkdf2(passBytes, Array.Empty<byte>(), LegacyPbkdf2Iterations, HashAlgorithmName.SHA256, KeySizeBytes);
            }
            finally
            {
                Array.Clear(passBytes, 0, passBytes.Length);
            }
        }

        private static byte[] EncryptAesGcm(ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, byte[] plainBytes, ReadOnlySpan<byte> associatedData)
        {
            GcmBlockCipher cipher = new GcmBlockCipher(new AesEngine());
            cipher.Init(true, new AeadParameters(new KeyParameter(key.ToArray()), TagSizeBytes * 8, nonce.ToArray(), associatedData.ToArray()));
            byte[] output = new byte[cipher.GetOutputSize(plainBytes.Length)];
            int length = cipher.ProcessBytes(plainBytes, 0, plainBytes.Length, output, 0);
            length += cipher.DoFinal(output, length);
            if (length != output.Length)
                Array.Resize(ref output, length);
            return output;
        }

        private static void DecryptAesGcm(ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, byte[] encrypted, ReadOnlySpan<byte> associatedData, byte[] plainBytes)
        {
            GcmBlockCipher cipher = new GcmBlockCipher(new AesEngine());
            cipher.Init(false, new AeadParameters(new KeyParameter(key.ToArray()), TagSizeBytes * 8, nonce.ToArray(), associatedData.ToArray()));
            int length = cipher.ProcessBytes(encrypted, 0, encrypted.Length, plainBytes, 0);
            length += cipher.DoFinal(plainBytes, length);
            if (length != plainBytes.Length)
                throw new CryptographicException("Invalid decrypted payload length.");
        }

        private static byte[] Pbkdf2(byte[] password, byte[] salt, int iterations, HashAlgorithmName hashAlgorithm, int outputLength)
        {
            int hashLength = hashAlgorithm == HashAlgorithmName.SHA512 ? 64 : 32;
            int blockCount = (outputLength + hashLength - 1) / hashLength;
            byte[] output = new byte[outputLength];
            byte[] saltBlock = new byte[salt.Length + 4];
            Buffer.BlockCopy(salt, 0, saltBlock, 0, salt.Length);

            using (HMAC hmac = hashAlgorithm == HashAlgorithmName.SHA512
                ? (HMAC)new HMACSHA512(password)
                : new HMACSHA256(password))
            {
                for (int block = 1; block <= blockCount; block++)
                {
                    int offset = salt.Length;
                    saltBlock[offset] = (byte)(block >> 24);
                    saltBlock[offset + 1] = (byte)(block >> 16);
                    saltBlock[offset + 2] = (byte)(block >> 8);
                    saltBlock[offset + 3] = (byte)block;

                    byte[] current = hmac.ComputeHash(saltBlock);
                    byte[] accumulator = (byte[])current.Clone();
                    for (int iteration = 1; iteration < iterations; iteration++)
                    {
                        byte[] next = hmac.ComputeHash(current);
                        Array.Clear(current, 0, current.Length);
                        current = next;
                        for (int i = 0; i < accumulator.Length; i++)
                            accumulator[i] ^= current[i];
                    }

                    int copyLength = Math.Min(hashLength, outputLength - ((block - 1) * hashLength));
                    Buffer.BlockCopy(accumulator, 0, output, (block - 1) * hashLength, copyLength);
                    Array.Clear(current, 0, current.Length);
                    Array.Clear(accumulator, 0, accumulator.Length);
                }
            }

            Array.Clear(saltBlock, 0, saltBlock.Length);
            return output;
        }

        private static void DeriveHkdfSha512(ReadOnlySpan<byte> inputKey, ReadOnlySpan<byte> salt, ReadOnlySpan<byte> info, Span<byte> output)
        {
            byte[] saltBytes = salt.IsEmpty ? new byte[64] : salt.ToArray();
            byte[] pseudoRandomKey;
            using (HMACSHA512 extract = new HMACSHA512(saltBytes))
                pseudoRandomKey = extract.ComputeHash(inputKey.ToArray());

            byte[] expandInput = new byte[info.Length + 1];
            info.CopyTo(expandInput);
            expandInput[expandInput.Length - 1] = 1;
            byte[] outputBlock;
            using (HMACSHA512 expand = new HMACSHA512(pseudoRandomKey))
                outputBlock = expand.ComputeHash(expandInput);

            outputBlock.AsSpan(0, output.Length).CopyTo(output);
            Array.Clear(saltBytes, 0, saltBytes.Length);
            Array.Clear(pseudoRandomKey, 0, pseudoRandomKey.Length);
            Array.Clear(expandInput, 0, expandInput.Length);
            Array.Clear(outputBlock, 0, outputBlock.Length);
        }

        private static void FillRandom(Span<byte> destination)
        {
            byte[] bytes = new byte[destination.Length];
            using (RandomNumberGenerator random = RandomNumberGenerator.Create())
                random.GetBytes(bytes);
            bytes.AsSpan().CopyTo(destination);
            Array.Clear(bytes, 0, bytes.Length);
        }
    }
    /*
     طریقه استفاده از دستور
    // روش پیشنهادی (بدون نیاز به IV ایستا):
    string encryptedText = await StringEncryptor.EncryptAsync(plainText, passPhrase);
    string decryptedText = await StringEncryptor.DecryptAsync(encryptedText, passPhrase);

    // روش سازگار با نسخه‌های قبل (دارای لایه دوم کلید با initVector):
    string encryptedText = await StringEncryptor.EncryptAsync(plainText, initVector, passPhrase);
    string decryptedText = await StringEncryptor.DecryptAsync(encryptedText, initVector, passPhrase);
     */
}
