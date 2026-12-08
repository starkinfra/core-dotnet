using System;
using System.Collections.Generic;
using System.Linq;
using EllipticCurve;
using Newtonsoft.Json.Linq;
using StarkCore;
using StarkCore.Error;
using StarkCore.Utils;
using Xunit;

namespace StarkCoreTests
{
    // The public key request is replaced by a stub (Parse.FetchPublicKeys), so no case here touches the network.
    public class TestParse : IDisposable
    {
        private const string Content = "{\"event\": {}}";
        private readonly Func<User, string, string, string, Dictionary<string, object>, JObject> originalFetcher;
        private readonly List<Dictionary<string, object>> queries = new List<Dictionary<string, object>>();
        private static readonly Project project = new Project("sandbox", "9999999999999999", new PrivateKey().toPem());
        private JObject body;

        public TestParse()
        {
            originalFetcher = Parse.FetchPublicKeys;
            Cache.StarkPublicKey = null;
            Parse.FetchPublicKeys = (user, host, apiVersion, sdkVersion, query) =>
            {
                queries.Add(query);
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

        private static string Verify(string signature)
        {
            return Parse.Verify(Content, signature, project, "bank", "v2", "0.0.0");
        }

        [Fact]
        public void TestSignatureFromSecondKeyIsAccepted()
        {
            PrivateKey second = new PrivateKey();
            body = BodyOf(new PrivateKey(), second);

            Assert.Equal(Content, Verify(Ecdsa.sign(Content, second).toBase64()));

            Assert.Single(queries);
        }

        [Fact]
        public void TestStaleCacheIsRefetchedAndReplaced()
        {
            PrivateKey newest = new PrivateKey();
            PrivateKey signer = new PrivateKey();
            Cache.StarkPublicKey = new PrivateKey().publicKey();
            body = BodyOf(newest, signer);

            Assert.Equal(Content, Verify(Ecdsa.sign(Content, signer).toBase64()));

            Assert.Single(queries);
            Assert.Equal(newest.publicKey().toPem(), Cache.StarkPublicKey.toPem());
        }

        [Fact]
        public void TestOlderKeyRemovedFromTheApiIsRejected()
        {
            PrivateKey newest = new PrivateKey();
            PrivateKey older = new PrivateKey();
            string signature = Ecdsa.sign(Content, older).toBase64();
            body = BodyOf(newest, older);
            Verify(signature);
            body = BodyOf(newest);

            Assert.Throws<InvalidSignatureError>(() => Verify(signature));
        }

        [Fact]
        public void TestOlderKeyIsCheckedAgainstAFreshList()
        {
            PrivateKey older = new PrivateKey();
            string signature = Ecdsa.sign(Content, older).toBase64();
            body = BodyOf(new PrivateKey(), older);

            Verify(signature);
            Verify(signature);

            Assert.Equal(2, queries.Count);
        }

        [Fact]
        public void TestEmptyResponseKeepsTheCachedKey()
        {
            PublicKey cached = new PrivateKey().publicKey();
            Cache.StarkPublicKey = cached;
            body = BodyOf();

            Assert.Throws<InvalidSignatureError>(() => Verify(Ecdsa.sign(Content, new PrivateKey()).toBase64()));

            Assert.Same(cached, Cache.StarkPublicKey);
        }

        [Fact]
        public void TestKeyPinnedAfterAFetchIsUsed()
        {
            PrivateKey newest = new PrivateKey();
            PrivateKey pinned = new PrivateKey();
            body = BodyOf(newest);
            Verify(Ecdsa.sign(Content, newest).toBase64());
            Cache.StarkPublicKey = pinned.publicKey();

            Assert.Equal(Content, Verify(Ecdsa.sign(Content, pinned).toBase64()));

            Assert.Single(queries);
        }

        [Fact]
        public void TestGetPublicKeyPemThrowsOnAnEmptyList()
        {
            body = BodyOf();

            Assert.Throws<InvalidOperationException>(() => Parse.GetPublicKeyPem(project, "bank", "v2", "0.0.0"));
        }

        [Fact]
        public void TestNoMatchRefetchesExactlyOnceAndFails()
        {
            Cache.StarkPublicKey = new PrivateKey().publicKey();
            body = BodyOf(new PrivateKey(), new PrivateKey());

            InvalidSignatureError error = Assert.Throws<InvalidSignatureError>(() => Verify(Ecdsa.sign(Content, new PrivateKey()).toBase64()));

            Assert.Equal("The provided signature and content do not match the Stark public key", error.Message);
            Assert.Single(queries);
        }

        [Fact]
        public void TestRequestAsksForTenKeys()
        {
            body = BodyOf(new PrivateKey());

            Parse.GetPublicKeyPem(project, "bank", "v2", "0.0.0");

            Assert.Equal(10, queries[0]["limit"]);
        }

        [Fact]
        public void TestFetchAlsoFillsTheSingleKeyCache()
        {
            PrivateKey first = new PrivateKey();
            body = BodyOf(first, new PrivateKey());

            Parse.GetPublicKeys(project, "bank", "v2", "0.0.0");

            Assert.Equal(first.publicKey().toPem(), Cache.StarkPublicKey.toPem());
        }

        [Fact]
        public void TestKeySetInTheSingleKeyCacheIsUsed()
        {
            PrivateKey signer = new PrivateKey();
            Cache.StarkPublicKey = signer.publicKey();

            Assert.Equal(Content, Verify(Ecdsa.sign(Content, signer).toBase64()));

            Assert.Empty(queries);
        }

        [Fact]
        public void TestEmptyPublicKeysIsInvalidSignature()
        {
            body = BodyOf();

            Assert.Throws<InvalidSignatureError>(() => Verify(Ecdsa.sign(Content, new PrivateKey()).toBase64()));

            Assert.Equal(2, queries.Count);
        }
    }
}
