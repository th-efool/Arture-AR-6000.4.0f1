using System.Reflection;
using OpenAI;
using OpenAI.RAG;
using UnityEngine;

namespace Arture.Config
{
    /// <summary>
    /// Pushes the values from <c>.env</c> (through the generated <see cref="ArtureEnv"/> constants) into the shared config
    /// assets, so every consumer that reads <c>OpenAIConfig.apiKey</c> or the RAG key fields sees the same value.
    /// The .asset files keep keys blank in git; <c>.env</c> is the only place to change them. Empty .env values never
    /// overwrite anything. Values are read by name so this compiles even before .env has been generated.
    /// </summary>
    public static class ArtureEnvBinder
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ApplyAtStartup() => Apply();

        /// <summary>Idempotent. Safe in edit mode too (in-memory only; nothing is saved to the assets).</summary>
        public static void Apply()
        {
            if (Value("Loaded") != "true") return;

            var openAI = Resources.Load<OpenAIConfig>("OpenAIConfig");
            if (openAI != null) Set(ref openAI.fallbackOpenAIApiKey, Value("OpenAIKey"));

            var rag = Resources.Load<RagConfig>("RagConfig");
            if (rag == null) return;
            Set(ref rag.supabaseApiKey, Value("SupabaseAnonKey"));
            Set(ref rag.supabaseUrl, Value("SupabaseUrl"));
            Set(ref rag.supabaseTable, Value("SupabaseTable"));
            Set(ref rag.supabaseRpcFunction, Value("SupabaseRpcFunction"));
            Set(ref rag.pineconeApiKey, Value("PineconeApiKey"));
            Set(ref rag.pineconeIndexHost, Value("PineconeIndexHost"));
            Set(ref rag.pineconeNamespace, Value("PineconeNamespace"));
            Set(ref rag.qdrantApiKey, Value("QdrantApiKey"));
            Set(ref rag.qdrantUrl, Value("QdrantUrl"));
            Set(ref rag.qdrantCollection, Value("QdrantCollection"));
        }

        /// <summary>Value of a generated constant, or "" when .env did not define it.</summary>
        public static string Value(string name)
        {
            var field = typeof(ArtureEnv).GetField(name, BindingFlags.Public | BindingFlags.Static);
            if (field == null) return string.Empty;
            object v = field.GetValue(null);
            return v is bool b ? (b ? "true" : "false") : v as string ?? string.Empty;
        }

        private static void Set(ref string field, string value)
        {
            if (!string.IsNullOrEmpty(value)) field = value;
        }
    }
}
