using System;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using EllipticCurve;
using StarkCore;
using System.Security.Cryptography;
using System.Xml.Linq;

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
            Signature signatureObject;
            try
            {
                signatureObject = Signature.fromBase64(signature);
            }
            catch
            {
                throw new Error.InvalidSignatureError("The provided signature is not valid");
            }

            if (VerifySignature(content, signatureObject, user, host, sdkVersion, apiVersion))
            {
                return content;
            }
            if (VerifySignature(content, signatureObject, user, host, sdkVersion, apiVersion, true))
            {
                return content;
            }

            throw new Error.InvalidSignatureError("The provided signature and content do not match the Stark public key");
        }

        public static bool VerifySignature(string content, Signature signature, User user, string host, string apiVersion, string sdkVersion, bool refresh = false)
        {

            // Only the newest key is cached: an older key is trusted only while a fresh /public-key still lists it.
            PublicKey cached = Utils.Cache.StarkPublicKey;
            List<PublicKey> publicKeys = cached is null || refresh
                ? GetPublicKeys(user, host, sdkVersion, apiVersion)
                : new List<PublicKey> { cached };

            return publicKeys.Any(publicKey => Ecdsa.verify(content, signature, publicKey));
        }

        public static PublicKey GetPublicKeyPem(User user, string host, string apiVersion, string sdkVersion)
        {
            return GetPublicKeys(user, host, apiVersion, sdkVersion).First();
        }

        public static List<PublicKey> GetPublicKeys(User user, string host, string apiVersion, string sdkVersion)
        {
            dynamic json = FetchPublicKeys(
                user,
                host,
                apiVersion,
                sdkVersion,
                new Dictionary<string, object> { { "limit", 10 } }
            );
            List<JObject> publicKeys = json.publicKeys.ToObject<List<JObject>>();
            List<PublicKey> publicKeyObjects = publicKeys.Select(publicKey => PublicKey.fromPem((string)publicKey["content"])).ToList();
            if (publicKeyObjects.Count > 0)
            {
                Utils.Cache.StarkPublicKey = publicKeyObjects[0];
            }
            return publicKeyObjects;
        }

        // Seam for tests: the default calls the API.
        public static Func<User, string, string, string, Dictionary<string, object>, JObject> FetchPublicKeys = (user, host, apiVersion, sdkVersion, query) =>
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
