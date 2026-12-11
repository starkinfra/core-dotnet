using System;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using EllipticCurve;
using StarkCore;
using System.Security.Cryptography;
using System.Xml.Linq;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("tests")]

namespace StarkCore.Utils
{
    public static class Parse
    {
        public static SubResource ParseAndVerify(string content, string signature, string resourceName,
            Api.ResourceMaker resourceMaker, User user, string host, string apiVersion, string sdkVersion, string key = null)
        {
            string verifiedContent = Verify(content, signature, user, host, apiVersion, sdkVersion);
            dynamic json = Utils.Json.Decode(verifiedContent);
            if (key != null)
            {
                json = json[key];
            }
            return Api.FromApiJson(resourceMaker, json);
        }

        public static string Verify(string content, string signature, User user, string host, string apiVersion, string sdkVersion)
        {
            Signature signatureObject = ParseSignature(signature);

            // Read the cache once: a second read could see another thread's write and skip the refresh or fetch twice.
            PublicKey cached = Utils.Cache.StarkPublicKey;
            if (cached != null && Ecdsa.verify(content, signatureObject, cached))
            {
                return content;
            }
            if (AnyKeyVerifies(content, signatureObject, FetchPublicKeyContents(user, host, apiVersion, sdkVersion)))
            {
                return content;
            }

            throw new Error.InvalidSignatureError("The provided signature and content do not match the Stark public key");
        }

        public static bool VerifySignature(string content, Signature signature, User user, string host, string apiVersion, string sdkVersion, bool refresh = false)
        {
            PublicKey cached = Utils.Cache.StarkPublicKey;
            if (cached != null && !refresh)
            {
                return Ecdsa.verify(content, signature, cached);
            }

            return AnyKeyVerifies(content, signature, FetchPublicKeyContents(user, host, apiVersion, sdkVersion));
        }

        public static PublicKey GetPublicKeyPem(User user, string host, string apiVersion, string sdkVersion)
        {
            foreach (string pem in FetchPublicKeyContents(user, host, apiVersion, sdkVersion))
            {
                PublicKey publicKey = TryParsePublicKey(pem);
                if (publicKey is null)
                {
                    continue;
                }
                Utils.Cache.StarkPublicKey = publicKey;
                return publicKey;
            }
            Utils.Cache.StarkPublicKey = null;
            throw new InvalidOperationException("The API listed no usable public key");
        }

        private static bool AnyKeyVerifies(string content, Signature signature, List<string> pems)
        {
            // Only the first usable listed key is cached: other keys are trusted only while /public-key lists them.
            bool isFirstUsableKey = true;
            foreach (string pem in pems)
            {
                PublicKey publicKey = TryParsePublicKey(pem);
                if (publicKey is null)
                {
                    continue;
                }
                if (isFirstUsableKey)
                {
                    Utils.Cache.StarkPublicKey = publicKey;
                    isFirstUsableKey = false;
                }
                if (Ecdsa.verify(content, signature, publicKey))
                {
                    return true;
                }
            }
            if (isFirstUsableKey)
            {
                Utils.Cache.StarkPublicKey = null;
            }
            return false;
        }

        private static List<string> FetchPublicKeyContents(User user, string host, string apiVersion, string sdkVersion)
        {
            JObject json;
            try
            {
                json = FetchPublicKeys(
                    user,
                    host,
                    apiVersion,
                    sdkVersion,
                    new Dictionary<string, object> { { "limit", 10 } }
                );
            }
            catch (JsonException)
            {
                throw new Error.UnknownError("The public key response could not be decoded");
            }
            JArray items = json["publicKeys"] as JArray;
            if (items is null)
            {
                throw new Error.UnknownError("The public key response has no publicKeys list");
            }
            List<string> contents = new List<string>();
            foreach (JToken item in items)
            {
                JToken content = (item as JObject)?["content"];
                if (content is null || content.Type != JTokenType.String)
                {
                    continue;
                }
                contents.Add((string)content);
            }
            return contents;
        }

        private static Signature ParseSignature(string signature)
        {
            try
            {
                return Signature.fromBase64(signature);
            }
            catch (Exception error) when (IsLibraryParseError(error))
            {
                throw new Error.InvalidSignatureError("The provided signature is not valid");
            }
        }

        private static PublicKey TryParsePublicKey(string pem)
        {
            try
            {
                PublicKey publicKey = PublicKey.fromPem(pem);
                return publicKey.curve.name == "secp256k1" ? publicKey : null;
            }
            catch (Exception error) when (IsLibraryParseError(error))
            {
                return null;
            }
        }

        // starkbank-ecdsa 1.3.3 raises these untyped exceptions for unreadable DER (signature or key); nothing else is swallowed.
        internal static bool IsLibraryParseError(Exception error)
        {
            return error is ArgumentException
                || error is FormatException
                || error is ArithmeticException
                || error is IndexOutOfRangeException;
        }

        // Seam for tests: the default calls the API.
        internal static Func<User, string, string, string, Dictionary<string, object>, JObject> FetchPublicKeys = (user, host, apiVersion, sdkVersion, query) =>
            Utils.Request.Fetch(
                host: host,
                apiVersion: apiVersion,
                sdkVersion: sdkVersion,
                method: Request.Get,
                path: "public-key",
                query: query,
                user: user
            ).Json();
    }
}
