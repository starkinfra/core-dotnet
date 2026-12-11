using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using EllipticCurve;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using StarkCore;
using StarkCore.Error;
using StarkCore.Utils;
using Xunit;

namespace StarkCoreTests
{
    public class TestParse : IDisposable
    {
        private const string Content = "{\"event\": {}}";
        private const string BadPem = "-----BEGIN PUBLIC KEY-----\nAAAA\n-----END PUBLIC KEY-----";
        private const string RsaPem = "-----BEGIN PUBLIC KEY-----\nMIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEA4ULgkCBdX9K902JLbnw7\nMLC8AQwxyDmfBUPj8Smc31BBNnLlWXwF4Fo8WANA4qXfzbtrCwKQrCzVPU7uBz3f\nscHxFhmLldhr97M1TbWKEeNsc3KArBD+mrNbmJ+3Z0NrmYv5B+CIf+9AefdtuIX8\nRQ5e0RJgF2yPbEiqgmA7XdbSMJ3WczQFS/eNo/MxqbLsGnO90WfUQOSPDDm2eCYo\nrE6ghdqfNV8cgV8rU7sDAOC+M6wP1X4ukOcHDvNuPpR8CWyLdarf5B7vy12EPVSb\nIHmEiM8vLyOxSASMg19jfygIgyYJM2IIoAn3RHKYNzbz3JnUw0VNQeEPYbJapOvi\nvwIDAQAB\n-----END PUBLIC KEY-----";
        private const string P256Pem = "-----BEGIN PUBLIC KEY-----\nMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEe9zqwLgdYDMLk5t4P3iLYYHAmy63\nLoVWr0/UzQLw86D0JJjuOvQDwEISRJy/CDAMiRzjZ7SK9o+sntrKucQOJg==\n-----END PUBLIC KEY-----";
        private const string Ed25519Pem = "-----BEGIN PUBLIC KEY-----\nMCowBQYDK2VwAyEAA92/ET1w8SECNSBtY1kim7IpzcBzCYwlzCSLyL+xEDc=\n-----END PUBLIC KEY-----";
        private readonly Func<User, string, string, string, Dictionary<string, object>, JObject> originalFetcher;
        private readonly List<Dictionary<string, object>> queries = new List<Dictionary<string, object>>();
        private static readonly Project project = new Project("sandbox", "9999999999999999", new PrivateKey().toPem());
        private readonly List<string[]> versions = new List<string[]>();
        private JObject body;
        private Exception thrown;

        public TestParse()
        {
            originalFetcher = Parse.FetchPublicKeys;
            Cache.StarkPublicKey = null;
            Parse.FetchPublicKeys = (user, host, apiVersion, sdkVersion, query) =>
            {
                queries.Add(query);
                versions.Add(new[] { apiVersion, sdkVersion });
                if (thrown != null)
                {
                    throw thrown;
                }
                return body;
            };
        }

        public void Dispose()
        {
            Parse.FetchPublicKeys = originalFetcher;
            Cache.StarkPublicKey = null;
        }

        private static JObject BodyOf(params PrivateKey[] privateKeys)
        {
            return new JObject
            {
                ["publicKeys"] = new JArray(privateKeys.Select(privateKey => new JObject { ["content"] = privateKey.publicKey().toPem() }))
            };
        }

        private static JObject BodyOfPems(params string[] pems)
        {
            return new JObject
            {
                ["publicKeys"] = new JArray(pems.Select(pem => new JObject { ["content"] = pem }))
            };
        }

        private static string PemOf(PrivateKey privateKey)
        {
            return privateKey.publicKey().toPem();
        }

        private static string PemWithBody(string body)
        {
            return "-----BEGIN PUBLIC KEY-----\n" + body + "\n-----END PUBLIC KEY-----";
        }

        private static string Sign(PrivateKey privateKey)
        {
            return Ecdsa.sign(Content, privateKey).toBase64();
        }

        private static string Verify(string signature)
        {
            return Parse.Verify(Content, signature, project, "bank", "v2", "0.0.0");
        }

        [Fact]
        public void TestSignatureFromSecondKeyIsAccepted()
        {
            PrivateKey second = new PrivateKey();
            body = BodyOf(new PrivateKey(), second);

            Assert.Equal(Content, Verify(Sign(second)));

            Assert.Single(queries);
            Assert.Equal(10, queries[0]["limit"]);
        }

        [Fact]
        public void TestCachedKeyIsUsedWithoutRequest()
        {
            PrivateKey signer = new PrivateKey();
            Cache.StarkPublicKey = signer.publicKey();

            Assert.Equal(Content, Verify(Sign(signer)));

            Assert.Empty(queries);
        }

        [Fact]
        public void TestStaleCacheIsRefetchedAndReplaced()
        {
            PrivateKey newest = new PrivateKey();
            PrivateKey signer = new PrivateKey();
            Cache.StarkPublicKey = new PrivateKey().publicKey();
            body = BodyOf(newest, signer);

            Assert.Equal(Content, Verify(Sign(signer)));

            Assert.Single(queries);
            Assert.Equal(PemOf(newest), Cache.StarkPublicKey.toPem());
        }

        [Fact]
        public void TestNoMatchRefetchesExactlyOnceAndFails()
        {
            Cache.StarkPublicKey = new PrivateKey().publicKey();
            body = BodyOf(new PrivateKey(), new PrivateKey());

            InvalidSignatureError error = Assert.Throws<InvalidSignatureError>(() => Verify(Sign(new PrivateKey())));

            Assert.Equal("The provided signature and content do not match the Stark public key", error.Message);
            Assert.Single(queries);
        }

        [Fact]
        public void TestKeyNoLongerListedIsRejected()
        {
            PrivateKey newest = new PrivateKey();
            PrivateKey older = new PrivateKey();
            body = BodyOf(newest, older);
            Verify(Sign(older));
            body = BodyOf(newest);

            Assert.Throws<InvalidSignatureError>(() => Verify(Sign(older)));
        }

        [Fact]
        public void TestTamperedContentIsRejected()
        {
            PrivateKey signer = new PrivateKey();
            body = BodyOf(signer);

            Assert.Throws<InvalidSignatureError>(() => Parse.Verify("{\"event\": {\"id\": \"tampered\"}}", Sign(signer), project, "bank", "v2", "0.0.0"));
        }

        [Fact]
        public void TestEmptyListIsInvalidAndClearsTheCache()
        {
            Cache.StarkPublicKey = new PrivateKey().publicKey();
            body = BodyOf();

            Assert.Throws<InvalidSignatureError>(() => Verify(Sign(new PrivateKey())));

            Assert.Single(queries);
            Assert.Null(Cache.StarkPublicKey);
        }

        [Fact]
        public void TestListWithoutUsableKeyClearsTheCache()
        {
            Cache.StarkPublicKey = new PrivateKey().publicKey();
            body = BodyOfPems(RsaPem, BadPem, P256Pem, Ed25519Pem);

            Assert.Throws<InvalidSignatureError>(() => Verify(Sign(new PrivateKey())));

            Assert.Null(Cache.StarkPublicKey);
        }

        [Fact]
        public void TestUnusableKeysAreSkipped()
        {
            PrivateKey signer = new PrivateKey();
            body = BodyOfPems(BadPem, RsaPem, PemOf(new PrivateKey()), P256Pem, PemOf(signer));

            Assert.Equal(Content, Verify(Sign(signer)));
        }

        // Bodies whose DER the library rejects, each with a different exception type it raises.
        [Theory]
        [InlineData("AgEB")]
        [InlineData("")]
        [InlineData("MFYwEAYHKoZIzj0CAQYFK4EEAAoDQgAEaw==")]
        [InlineData("5")]
        public void TestPemWithMalformedDerIsSkipped(string pemBody)
        {
            PrivateKey signer = new PrivateKey();
            body = BodyOfPems(PemWithBody(pemBody), PemOf(signer));

            Assert.Equal(Content, Verify(Sign(signer)));
        }

        [Fact]
        public void TestItemsThatAreNotUsableObjectsAreSkipped()
        {
            PrivateKey signer = new PrivateKey();
            body = new JObject
            {
                ["publicKeys"] = new JArray(
                    JValue.CreateNull(),
                    new JValue(5),
                    new JArray(),
                    new JObject(),
                    new JObject { ["content"] = 5 },
                    new JObject { ["content"] = PemOf(signer) }
                )
            };

            Assert.Equal(Content, Verify(Sign(signer)));
        }

        [Fact]
        public void TestOnlyTheFirstUsableKeyIsCached()
        {
            PrivateKey first = new PrivateKey();
            PrivateKey signer = new PrivateKey();
            body = BodyOfPems(BadPem, P256Pem, PemOf(first), PemOf(signer));

            Verify(Sign(signer));
            Verify(Sign(first));

            Assert.Equal(PemOf(first), Cache.StarkPublicKey.toPem());
            Assert.Single(queries);
        }

        // Well-formed DER with the wrong structure, truncated DER, empty and null must end as the SDK's own error, with no request.
        [Theory]
        [InlineData("AgEB")]
        [InlineData("MAQwADAA")]
        [InlineData("MEUCIQ==")]
        [InlineData("AAAA")]
        [InlineData("")]
        [InlineData(null)]
        public void TestMalformedSignatureMakesNoRequest(string signature)
        {
            body = BodyOf(new PrivateKey());

            InvalidSignatureError error = Assert.Throws<InvalidSignatureError>(() => Verify(signature));

            Assert.Equal("The provided signature is not valid", error.Message);
            Assert.Empty(queries);
        }

        // Well-formed DER with r = 0 is a forged signature, not a malformed one: it costs the one public key request.
        [Fact]
        public void TestOutOfRangeSignatureIsInvalidAfterOneRequest()
        {
            body = BodyOf(new PrivateKey());

            InvalidSignatureError error = Assert.Throws<InvalidSignatureError>(() => Verify("MAYCAQACAQE="));

            Assert.Equal("The provided signature and content do not match the Stark public key", error.Message);
            Assert.Single(queries);
        }

        [Fact]
        public void TestMissingOrInvalidPublicKeysAreUnknownErrorsAndKeepTheCache()
        {
            PublicKey cached = new PrivateKey().publicKey();
            JObject[] bodies = { new JObject(), new JObject { ["publicKeys"] = "text" } };

            foreach (JObject invalidBody in bodies)
            {
                Cache.StarkPublicKey = cached;
                body = invalidBody;

                Assert.Throws<UnknownError>(() => Verify(Sign(new PrivateKey())));
                Assert.Same(cached, Cache.StarkPublicKey);
            }
        }

        [Fact]
        public void TestNonJsonBodyRaisesUnknownError()
        {
            thrown = new JsonReaderException("Error parsing boolean value.");

            Assert.Throws<UnknownError>(() => Verify(Sign(new PrivateKey())));
        }

        [Fact]
        public void TestNonJsonBodyErrorMessageHasNoPartOfTheBody()
        {
            thrown = Assert.ThrowsAny<JsonException>(() => Json.Decode("{\"publicKeys\": [secretvalue]}"));

            UnknownError error = Assert.Throws<UnknownError>(() => Verify(Sign(new PrivateKey())));

            Assert.DoesNotContain("secretvalue", error.Message);
            Assert.DoesNotContain("value: s", error.Message);
            Assert.DoesNotContain("Path", error.Message);
        }

        [Fact]
        public void TestFetcherErrorsReachTheCallerUnchangedAndKeepTheCache()
        {
            PublicKey cached = new PrivateKey().publicKey();
            Exception[] errors = {
                new InternalServerError(),
                new InputErrors("{\"errors\": [{\"code\": \"invalidCredentials\", \"message\": \"bad\"}]}"),
                new ArgumentException("not from the key parser")
            };

            foreach (Exception error in errors)
            {
                Cache.StarkPublicKey = cached;
                thrown = error;

                Assert.Same(error, Assert.ThrowsAny<Exception>(() => Verify(Sign(new PrivateKey()))));
                Assert.Same(cached, Cache.StarkPublicKey);
            }
        }

        [Fact]
        public void TestKeyRequestReceivesTheApiVersionThenTheSdkVersion()
        {
            PrivateKey signer = new PrivateKey();
            body = BodyOf(signer);

            Verify(Sign(signer));

            Assert.Equal(new[] { "v2", "0.0.0" }, Assert.Single(versions));
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"errors\": null}")]
        [InlineData("{\"errors\": [\"x\"]}")]
        [InlineData("{\"errors\": {}}")]
        [InlineData("{\"errors\": \"x\"}")]
        [InlineData("{\"errors\": 5}")]
        public void TestInputErrorsWithoutUsableErrorsRaisesUnknownError(string content)
        {
            Assert.Throws<UnknownError>(() => new InputErrors(content));
        }

        [Theory]
        [InlineData("{\"secretvalue\": 1}")]
        [InlineData("{\"errors\": null, \"secretvalue\": 1}")]
        [InlineData("{\"errors\": [\"secretvalue\"]}")]
        [InlineData("{\"errors\": {\"secretvalue\": 1}}")]
        [InlineData("{\"errors\": \"secretvalue\"}")]
        [InlineData("{\"errors\": 5, \"secretvalue\": 1}")]
        public void TestUnknownErrorFromInputErrorsHasNoPartOfTheBody(string content)
        {
            UnknownError error = Assert.Throws<UnknownError>(() => new InputErrors(content));

            Assert.DoesNotContain("secretvalue", error.Message);
            Assert.DoesNotContain(content, error.Message);
        }

        [Fact]
        public void TestGetPublicKeyPemClearsTheCacheAndThrowsWhenNoneIsUsable()
        {
            Cache.StarkPublicKey = new PrivateKey().publicKey();
            body = BodyOfPems(RsaPem);

            Assert.Throws<InvalidOperationException>(() => Parse.GetPublicKeyPem(project, "bank", "v2", "0.0.0"));

            Assert.Null(Cache.StarkPublicKey);
        }

        [Fact]
        public void TestVerifySignatureWithRefreshRequestsTheApiVersionThenTheSdkVersion()
        {
            PrivateKey signer = new PrivateKey();
            body = BodyOf(signer);

            Parse.VerifySignature(Content, Ecdsa.sign(Content, signer), project, "bank", "v2", "0.0.0", refresh: true);

            Assert.Equal(new[] { "v2", "0.0.0" }, Assert.Single(versions));
            Assert.Equal(10, Assert.Single(queries)["limit"]);
        }

        [Fact]
        public void TestVerifySignatureWithRefreshAcceptsTheSecondKeyAndCachesTheFirstUsableOne()
        {
            PrivateKey first = new PrivateKey();
            PrivateKey second = new PrivateKey();
            Cache.StarkPublicKey = new PrivateKey().publicKey();
            body = BodyOfPems(P256Pem, PemOf(first), PemOf(second));

            bool isValid = Parse.VerifySignature(Content, Ecdsa.sign(Content, second), project, "bank", "v2", "0.0.0", refresh: true);

            Assert.True(isValid);
            Assert.Equal(PemOf(first), Cache.StarkPublicKey.toPem());
        }

        [Fact]
        public void TestVerifySignatureWithRefreshClearsTheCacheWhenNoKeyIsUsable()
        {
            Cache.StarkPublicKey = new PrivateKey().publicKey();
            body = BodyOfPems(RsaPem, BadPem, P256Pem, Ed25519Pem);

            bool isValid = Parse.VerifySignature(Content, Ecdsa.sign(Content, new PrivateKey()), project, "bank", "v2", "0.0.0", refresh: true);

            Assert.False(isValid);
            Assert.Null(Cache.StarkPublicKey);
        }

        public static IEnumerable<object[]> ParseErrors => new[]
        {
            new object[] { new ArgumentException(), true },
            new object[] { new ArgumentOutOfRangeException(), true },
            new object[] { new FormatException(), true },
            new object[] { new ArithmeticException(), true },
            new object[] { new OverflowException(), true },
            new object[] { new IndexOutOfRangeException(), true },
            new object[] { new InvalidOperationException(), false },
            new object[] { new NullReferenceException(), false },
            new object[] { new InvalidCastException(), false }
        };

        // The filter shared by both parse catches (signature and public key) lets only the library's DER errors through.
        [Theory]
        [MemberData(nameof(ParseErrors))]
        public void TestOnlyLibraryParseErrorsAreSwallowed(Exception error, bool isLibraryError)
        {
            Assert.Equal(isLibraryError, Parse.IsLibraryParseError(error));
        }

        // A flipper thread alternates the cache between cold and the newest key while another verifies an older key's events.
        // Verify must read the cache once: a second read could skip the refresh (valid event rejected) or fetch twice.
        [Fact]
        public void TestCacheChangingDuringVerificationNeverRejectsAnOlderKeyOrFetchesTwice()
        {
            const int verificationCount = 3000;
            PrivateKey oldSigner = new PrivateKey();
            PrivateKey newest = new PrivateKey();
            PublicKey newestPublicKey = newest.publicKey();
            string signature = Sign(oldSigner);
            JObject listedKeys = BodyOf(newest, oldSigner);
            int queryCount = 0;
            Parse.FetchPublicKeys = (user, host, apiVersion, sdkVersion, query) =>
            {
                Interlocked.Increment(ref queryCount);
                return listedKeys;
            };
            bool isDone = false;
            Thread flipper = new Thread(() =>
            {
                while (!Volatile.Read(ref isDone))
                {
                    Cache.StarkPublicKey = newestPublicKey;
                    Cache.StarkPublicKey = null;
                }
            })
            {
                IsBackground = true
            };
            List<string> failures = new List<string>();

            flipper.Start();
            try
            {
                for (int index = 0; index < verificationCount; index++)
                {
                    int before = Volatile.Read(ref queryCount);
                    try
                    {
                        Verify(signature);
                    }
                    catch (InvalidSignatureError)
                    {
                        failures.Add("rejected a valid event at " + index);
                    }
                    if (Volatile.Read(ref queryCount) - before > 1)
                    {
                        failures.Add("fetched twice at " + index);
                    }
                }
            }
            finally
            {
                Volatile.Write(ref isDone, true);
                flipper.Join();
            }

            Assert.Empty(failures);
        }
    }
}
