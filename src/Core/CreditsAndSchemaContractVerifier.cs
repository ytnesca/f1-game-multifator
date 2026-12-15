using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace F1Sim.Core;

/// <summary>
/// Central governance verifier validating all 6 Multi-IA JSON schemas in <c>schemas/</c>
/// and enforcing the exclusive producer credit rule across UI and metadata contracts.
/// </summary>
public static class CreditsAndSchemaContractVerifier
{
    public static readonly IReadOnlyList<string> RequiredSchemaFiles = new[]
    {
        "physics_contract.json",
        "economy_isolation_contract.json",
        "art_manifest.json",
        "ui_screens.json",
        "modular_packages_schema.json",
        "mods_manifest_schema.json"
    };

    public static void VerifyAllSixSchemasAndExclusiveCredits(string repositoryRootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRootPath);
        string schemasDir = Path.Combine(repositoryRootPath, "schemas");
        if (!Directory.Exists(schemasDir))
            throw new DirectoryNotFoundException($"Diretório de contratos ausente: {schemasDir}");

        foreach (string file in RequiredSchemaFiles)
        {
            string fullPath = Path.Combine(schemasDir, file);
            if (!File.Exists(fullPath))
                throw new FileNotFoundException($"Contrato obrigatório ausente em schemas/: {file}", fullPath);

            using var doc = JsonDocument.Parse(File.ReadAllBytes(fullPath));
            if (!doc.RootElement.TryGetProperty("schema_version", out var ver) ||
                string.IsNullOrWhiteSpace(ver.GetString()))
            {
                throw new InvalidDataException($"Campo 'schema_version' ausente ou inválido em {file}.");
            }
        }

        // Verify exclusive producer credit in schemas/ui_screens.json
        using var uiDoc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(schemasDir, "ui_screens.json")));
        var creditNode = uiDoc.RootElement.GetProperty("global_ui_rules").GetProperty("exclusive_producer_credit");
        string creditName = creditNode.GetProperty("display_name").GetString() ?? string.Empty;
        bool allowOthers = creditNode.GetProperty("allow_additional_names").GetBoolean();

        if (creditName != OfficialCreditsMetadata.ProducerFullName || allowOthers)
            throw new InvalidDataException("Violação de créditos: apenas Ruan Matheus Gleydson Correia de Moraes (Ruan Moraes) é autorizado como Produtor.");

        int screenCount = uiDoc.RootElement.GetProperty("mandatory_16_screens").GetArrayLength();
        if (screenCount != 16)
            throw new InvalidDataException($"Esperadas 16 telas obrigatórias em ui_screens.json, encontradas {screenCount}.");

        string premiumLabel = uiDoc.RootElement.GetProperty("global_ui_rules")
            .GetProperty("wallet_visual_separation")
            .GetProperty("PremiumCurrency")
            .GetProperty("label_pt_br")
            .GetString() ?? string.Empty;
        if (premiumLabel != "Créditos Premium")
            throw new InvalidDataException($"Rótulo inválido para PremiumCurrency em ui_screens.json: '{premiumLabel}'.");

        using var artDoc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(schemasDir, "art_manifest.json")));
        string wingFrontRule = artDoc.RootElement.GetProperty("glb_hierarchy_standard")
            .GetProperty("conditional_node_rules")
            .GetProperty("wing_front")
            .GetString() ?? string.Empty;
        if (!wingFrontRule.StartsWith("present as empty locator", StringComparison.Ordinal))
            throw new InvalidDataException($"Regra 'wing_front' com erro de digitação em art_manifest.json: '{wingFrontRule}'.");
    }
}
