using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Arture.Spatial;
using Newtonsoft.Json.Linq;
using OpenAI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class MachineInteractionValidator
{
    private const string WaterPumpPrefabPath = "Assets/Resources/Machines/WaterPump.prefab";
    private const string MachineToolsJsonPath = "Assets/MachineTools.json";
    private const string SampleScenePath = "Assets/Scenes/SampleScene.unity";
    private const string ReportPath = "Temp/MachineInteractionValidationReport.txt";
    private const string RunOnceSessionKey = "Arture.MachineInteractionValidator.RanV2";

    [InitializeOnLoadMethod]
    private static void RunValidationOnLoadOnce()
    {
        if (SessionState.GetBool(RunOnceSessionKey, false))
            return;

        SessionState.SetBool(RunOnceSessionKey, true);
        EditorApplication.delayCall += () =>
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
            {
                RunFullValidation();
            }
        };
    }

    [MenuItem("Tools/Arture/Validate Machine Interaction System")]
    public static void RunFullValidation()
    {
        var logLines = new List<string>();
        int passed = 0;
        int failed = 0;

        void AssertCheck(string testName, bool condition, string details)
        {
            if (condition)
            {
                passed++;
                string msg = $"[PASS] {testName}: {details}";
                logLines.Add(msg);
                Debug.Log($"[MachineInteractionValidator] {msg}");
            }
            else
            {
                failed++;
                string msg = $"[FAIL] {testName}: {details}";
                logLines.Add(msg);
                Debug.LogError($"[MachineInteractionValidator] {msg}");
            }
        }

        logLines.Add($"=== Machine Interaction Validation Report ({DateTime.Now:yyyy-MM-dd HH:mm:ss}) ===");

        // 0. Inspect assets & shader
        Shader focusShader = Resources.Load<Shader>("MachineFocus");
        AssertCheck("Shader Asset & Support",
            focusShader != null && focusShader.isSupported,
            focusShader != null ? $"Loaded '{focusShader.name}' (supported={focusShader.isSupported})" : "Resources.Load<Shader>('MachineFocus') returned null");

        GameObject pumpPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WaterPumpPrefabPath);
        TextAsset toolsJson = AssetDatabase.LoadAssetAtPath<TextAsset>(MachineToolsJsonPath);
        Shader symbolShader = Resources.Load<Shader>("SpatialSymbol");

        AssertCheck("Prefab & Tool Assets Loaded",
            pumpPrefab != null && toolsJson != null && symbolShader != null,
            $"WaterPump={pumpPrefab != null}, MachineTools.json={toolsJson != null}, SpatialSymbol shader={symbolShader != null}");

        bool messageToolRegisteredInSchema = false;
        if (toolsJson != null)
        {
            try
            {
                JObject schema = JObject.Parse(toolsJson.text);
                JArray toolDefinitions = schema["tools"] as JArray;
                messageToolRegisteredInSchema = toolDefinitions != null && toolDefinitions.Any(tool =>
                    string.Equals(tool["name"]?.ToString(), "Machine_ShowMessage", StringComparison.Ordinal));
            }
            catch (Exception ex)
            {
                Debug.LogError($"[MachineInteractionValidator] Could not parse MachineTools.json: {ex.Message}");
            }
        }
        AssertCheck("Machine_ShowMessage Tool Schema",
            messageToolRegisteredInSchema,
            $"registered={messageToolRegisteredInSchema}");

        // Open isolated preview scene so SampleScene is never dirtied during testing
        Scene previewScene = EditorSceneManager.NewPreviewScene();
        try
        {
            GameObject camGo = new GameObject("PreviewARCamera");
            SceneManager.MoveGameObjectToScene(camGo, previewScene);
            Camera previewCam = camGo.AddComponent<Camera>();
            camGo.tag = "MainCamera";
            camGo.transform.position = new Vector3(0.17f, 0.5f, 2.2f);
            camGo.transform.LookAt(new Vector3(0.17f, 0.25f, 3.95f));

            GameObject pumpInstance = (GameObject)PrefabUtility.InstantiatePrefab(pumpPrefab, previewScene);
            pumpInstance.transform.position = new Vector3(0.17f, 0f, 3.95f);

            MachineProfile profile = pumpInstance.GetComponent<MachineProfile>();
            MachineInteraction interaction = pumpInstance.GetComponent<MachineInteraction>();
            if (interaction == null)
                interaction = pumpInstance.AddComponent<MachineInteraction>();

            interaction.ShowCards = true;

            // Snapshot original sharedMaterials for every renderer on the machine
            Renderer[] allRenderers = pumpInstance.GetComponentsInChildren<Renderer>(true);
            var originalMaterialSnapshot = new Dictionary<Renderer, Material[]>();
            foreach (Renderer r in allRenderers)
            {
                originalMaterialSnapshot[r] = (Material[])r.sharedMaterials.Clone();
            }

            // 1. Test Machine_GetComponents
            JObject getCompsResult = interaction.Machine_GetComponents(new JObject());
            JArray compsArray = getCompsResult["components"] as JArray;
            AssertCheck("1. Machine_GetComponents",
                getCompsResult["ok"]?.Value<bool>() == true &&
                getCompsResult["machineType"]?.ToString() == nameof(MachineType.CentrifugalWaterPump) &&
                compsArray != null && compsArray.Count == 14 &&
                compsArray.All(c => c["canHighlight"]?.Value<bool>() == true),
                $"ok={getCompsResult["ok"]}, machineType={getCompsResult["machineType"]}, count={compsArray?.Count}");

            JObject typedMessage = interaction.Machine_ShowMessage(new JObject
            {
                ["type"] = "warning",
                ["text"] = "Check the pump casing before operation.",
                ["component"] = "PumpCasing",
                ["direction"] = "left"
            });
            TextPanelIndicator typedCard = interaction.ActiveCard;
            AssertCheck("Typed Message Card (SpatialPresenter)",
                typedMessage["ok"]?.Value<bool>() == true &&
                typedMessage["uiDisplayed"]?.Value<bool>() == true &&
                typedCard != null && typedCard.gameObject.scene == previewScene &&
                typedCard.Body == "Check the pump casing before operation." &&
                typedCard.Tone == Tone.Warning &&
                typedCard.Anchor != null && typedCard.Anchor.IsAlive,
                $"ok={typedMessage["ok"]}, uiDisplayed={typedMessage["uiDisplayed"]}, scene={typedCard?.gameObject.scene.name}, tone={typedCard?.Tone}, anchor={typedCard?.Anchor?.Label}");

            JObject arrowMessage = interaction.Machine_ShowMessage(new JObject
            {
                ["type"] = "turn_arrow",
                ["text"] = "Turn the coupling guard bolt clockwise.",
                ["component"] = "CouplingGuard",
                ["direction"] = "right"
            });
            var arrow = interaction.ActiveSymbol as SymbolIndicator;
            AssertCheck("Direction Message Adds a 3D Arrow",
                arrowMessage["ok"]?.Value<bool>() == true && arrow != null &&
                arrow.SymbolSpec.Arrow == ArrowVariant.RotateClockwise &&
                arrow.GetComponentsInChildren<MeshRenderer>().Length > 0,
                $"ok={arrowMessage["ok"]}, arrow={arrow != null}, variant={arrow?.SymbolSpec.Arrow}");

            // Find specific component transforms for verification
            Transform electricMotorTr = profile.Components.First(c => c.ComponentValue == (int)MachineDefinitions.CentrifugalWaterPump.ElectricMotor).GameObjectRef.transform;
            Transform terminalBoxTr = profile.Components.First(c => c.ComponentValue == (int)MachineDefinitions.CentrifugalWaterPump.MotorTerminalBox).GameObjectRef.transform;
            Transform pumpCasingTr = profile.Components.First(c => c.ComponentValue == (int)MachineDefinitions.CentrifugalWaterPump.PumpCasing).GameObjectRef.transform;
            Transform impellerTr = profile.Components.First(c => c.ComponentValue == (int)MachineDefinitions.CentrifugalWaterPump.Impeller).GameObjectRef.transform;

            // 2. Test external component (ElectricMotor) and verify child sub-component exclusion
            JObject showMotor = interaction.Machine_ShowAnswer(new JObject
            {
                ["component"] = "ElectricMotor",
                ["answer"] = "Converts electrical energy into rotational mechanical power."
            });

            Renderer motorOwnRenderer = electricMotorTr.GetComponentsInChildren<Renderer>()
                .First(r => !r.transform.IsChildOf(terminalBoxTr) && !r.name.EndsWith("_OutlineHalo"));
            Renderer terminalBoxRenderer = terminalBoxTr.GetComponentsInChildren<Renderer>()
                .First(r => !r.name.EndsWith("_OutlineHalo"));

            bool motorOpaque = motorOwnRenderer.sharedMaterial.renderQueue < 2500;
            bool terminalBoxFaded = terminalBoxRenderer.sharedMaterial.renderQueue >= 3000;

            AssertCheck("2. External Component (ElectricMotor) & Subtree Exclusion",
                showMotor["ok"]?.Value<bool>() == true &&
                showMotor["highlighted"]?.Value<bool>() == true &&
                showMotor["uiDisplayed"]?.Value<bool>() == true &&
                interaction.OutlineObjects.Count > 0 &&
                motorOpaque && terminalBoxFaded,
                $"highlighted={showMotor["highlighted"]}, uiDisplayed={showMotor["uiDisplayed"]}, outlines={interaction.OutlineObjects.Count}, motorOpaque={motorOpaque}, childTerminalBoxFaded={terminalBoxFaded}");

            // 3. Test switching to internal component (Impeller inside PumpCasing)
            JObject showImpeller = interaction.Machine_ShowAnswer(new JObject
            {
                ["component"] = "Impeller",
                ["answer"] = "Rotates to transfer energy to the water, increasing velocity and pressure."
            });

            Renderer impellerRenderer = impellerTr.GetComponentsInChildren<Renderer>()
                .First(r => !r.name.EndsWith("_OutlineHalo"));
            Renderer casingRenderer = pumpCasingTr.GetComponentsInChildren<Renderer>()
                .First(r => !r.transform.IsChildOf(impellerTr) && !r.name.EndsWith("_OutlineHalo"));

            bool impellerOpaque = impellerRenderer.sharedMaterial.renderQueue < 2500 &&
                                  impellerRenderer.sharedMaterial.GetInt("_ZWrite") == 1;
            bool casingTransparentReveal = casingRenderer.sharedMaterial.renderQueue >= 3000 &&
                                           casingRenderer.sharedMaterial.GetInt("_ZWrite") == 0 &&
                                           casingRenderer.sharedMaterial.color.a > 0f &&
                                           casingRenderer.sharedMaterial.color.a < 1f;

            AssertCheck("3. Internal Component Reveal (Impeller inside PumpCasing)",
                showImpeller["ok"]?.Value<bool>() == true &&
                showImpeller["highlighted"]?.Value<bool>() == true &&
                showImpeller["uiDisplayed"]?.Value<bool>() == true &&
                impellerOpaque && casingTransparentReveal &&
                interaction.ActiveCard != null &&
                interaction.ActiveCard.Title.Contains("Impeller"),
                $"impellerOpaque={impellerOpaque}, casingTransparentReveal={casingTransparentReveal} (alpha={casingRenderer.sharedMaterial.color.a:F2}, queue={casingRenderer.sharedMaterial.renderQueue})");

            // 4. Test asking a follow-up question about the same component (Impeller)
            int outlineCountBeforeFollowUp = interaction.OutlineObjects.Count;
            int matCountBeforeFollowUp = interaction.ActiveRuntimeMaterialCount;

            JObject followUpImpeller = interaction.Machine_ShowAnswer(new JObject
            {
                ["component"] = "Impeller",
                ["answer"] = "Follow-up: The impeller vanes accelerate water radially outward into the volute."
            });

            int activeLabelsInScene = previewScene.GetRootGameObjects()
                .Sum(go => go.GetComponentsInChildren<TextPanelIndicator>(true).Count(u => u != null && !u.Removing));

            AssertCheck("4. Follow-Up Question on Same Component (No Accumulation)",
                followUpImpeller["ok"]?.Value<bool>() == true &&
                interaction.ActiveCard != null &&
                interaction.ActiveCard.Body.Contains("Follow-up:") &&
                activeLabelsInScene == 1 &&
                interaction.OutlineObjects.Count == outlineCountBeforeFollowUp &&
                interaction.ActiveRuntimeMaterialCount == matCountBeforeFollowUp,
                $"activeLabels={activeLabelsInScene}, outlines={interaction.OutlineObjects.Count}, runtimeMats={interaction.ActiveRuntimeMaterialCount}");

            // 5. Test Transformation Tools while selection is active
            // The card's anchor follows the highlighted part live (the presenter places the card from it every frame).
            interaction.ActiveCard.Anchor.TryGetBounds(out Bounds boundsBefore);
            Vector3 posBefore = boundsBefore.center;
            interaction.Machine_Translate(new JObject { ["x"] = 0.25f, ["y"] = 0.15f, ["z"] = -0.1f });
            interaction.ActiveCard.Anchor.TryGetBounds(out Bounds boundsAfterTranslate);
            Vector3 posAfterTranslate = boundsAfterTranslate.center;

            interaction.Machine_Rotate(new JObject { ["axis"] = "y", ["degrees"] = 45f });
            interaction.Machine_SetScale(new JObject { ["multiplier"] = 1.25f });
            interaction.ActiveCard.Anchor.TryGetBounds(out Bounds boundsAfterScale);

            AssertCheck("5. Transform Tools (Translate, Rotate, Scale) Follow Selection",
                Vector3.Distance(posBefore, posAfterTranslate) > 0.2f &&
                boundsAfterScale.size.magnitude > boundsAfterTranslate.size.magnitude &&
                interaction.OutlineObjects.All(o => o != null && o.transform.IsChildOf(impellerTr)),
                $"anchorMoved={(posAfterTranslate - posBefore)}, scaledSize={boundsAfterScale.size.magnitude:F3}");

            // 6. Cards turned off must still highlight
            interaction.ShowCards = false;
            JObject showWithoutUI = interaction.Machine_ShowAnswer(new JObject
            {
                ["component"] = "PumpCasing",
                ["answer"] = "Encloses the impeller chamber."
            });

            AssertCheck("6. Missing UI Reference Does Not Block Highlight",
                showWithoutUI["ok"]?.Value<bool>() == true &&
                showWithoutUI["highlighted"]?.Value<bool>() == true &&
                showWithoutUI["highlightStatus"]?.ToString() == "ok" &&
                showWithoutUI["uiDisplayed"]?.Value<bool>() == false &&
                showWithoutUI["uiStatus"]?.ToString() == "error" &&
                !string.IsNullOrEmpty(showWithoutUI["uiError"]?.ToString()) &&
                interaction.OutlineObjects.Count > 0,
                $"ok={showWithoutUI["ok"]}, highlighted={showWithoutUI["highlighted"]}, uiDisplayed={showWithoutUI["uiDisplayed"]}, uiError='{showWithoutUI["uiError"]}'");

            interaction.ShowCards = true;

            // 7. Test Invalid Component Requests
            JObject invalidComp = interaction.Machine_ShowAnswer(new JObject
            {
                ["component"] = "NonExistentFluxCapacitor",
                ["answer"] = "Invalid part."
            });
            JObject emptyComp = interaction.Machine_ShowAnswer(new JObject
            {
                ["component"] = "",
                ["answer"] = "Empty part."
            });

            AssertCheck("7. Invalid Component Requests Rejected Cleanly",
                invalidComp["ok"]?.Value<bool>() == false &&
                emptyComp["ok"]?.Value<bool>() == false &&
                !string.IsNullOrEmpty(invalidComp["error"]?.ToString()),
                $"invalidError='{invalidComp["error"]}'");

            // 8. Test Clearing Selection & Exact Material Restoration
            interaction.Machine_ShowAnswer(new JObject
            {
                ["component"] = "Impeller",
                ["answer"] = "Testing clear restoration."
            });
            interaction.OnUserSpeaking(true); // Simulates next spoken query starting

            bool allMaterialsRestored = true;
            foreach (var kvp in originalMaterialSnapshot)
            {
                Renderer r = kvp.Key;
                Material[] expected = kvp.Value;
                Material[] actual = r.sharedMaterials;
                if (actual.Length != expected.Length)
                {
                    allMaterialsRestored = false;
                    break;
                }
                for (int i = 0; i < expected.Length; i++)
                {
                    if (actual[i] != expected[i])
                    {
                        allMaterialsRestored = false;
                        break;
                    }
                }
            }

            int remainingOutlines = pumpInstance.GetComponentsInChildren<Transform>(true)
                .Count(t => t.name.EndsWith("_OutlineHalo"));

            AssertCheck("8. Clear on Next Question & Exact Material Restoration",
                allMaterialsRestored &&
                interaction.ActiveCard == null &&
                interaction.OutlineObjects.Count == 0 &&
                interaction.ActiveRendererStateCount == 0 &&
                interaction.ActiveRuntimeMaterialCount == 0 &&
                remainingOutlines == 0,
                $"allMaterialsRestored={allMaterialsRestored}, activeCard={interaction.ActiveCard != null}, remainingOutlines={remainingOutlines}, runtimeMats={interaction.ActiveRuntimeMaterialCount}");

            // 10. A running procedure step must survive multi-part highlights and answers (regression: it used to be wiped).
            interaction.SetPinnedFocus("ElectricMotor", "Step 2/5 · Isolate motor", "Switch off and lock the supply.", "warning", "right");
            bool stepCardShown = interaction.PinnedCard != null;
            interaction.Machine_Highlight(new JObject
            {
                ["components"] = new JArray("PumpCasing", "Impeller", "SuctionFlange"),
                ["title"] = "Water path",
                ["answer"] = "Water enters the suction flange and leaves through the casing."
            });
            Renderer stepRenderer = electricMotorTr.GetComponentsInChildren<Renderer>()
                .First(r => !r.transform.IsChildOf(terminalBoxTr) && !r.name.EndsWith("_OutlineHalo"));
            Renderer impellerNow = impellerTr.GetComponentsInChildren<Renderer>().First(r => !r.name.EndsWith("_OutlineHalo"));
            bool stepStillHighlighted = stepRenderer.sharedMaterial.renderQueue < 2500;
            bool groupHighlighted = impellerNow.sharedMaterial.renderQueue < 2500;
            bool bothCards = interaction.PinnedCard != null && interaction.ActiveCard != null && interaction.PinnedCard != interaction.ActiveCard;
            AssertCheck("10a. Multi-Highlight Keeps the Procedure Step Part and Card",
                stepCardShown && stepStillHighlighted && groupHighlighted && bothCards && interaction.ActiveTags.Count == 3,
                $"stepCard={stepCardShown}, stepStillHighlighted={stepStillHighlighted}, groupHighlighted={groupHighlighted}, bothCards={bothCards}, tags={interaction.ActiveTags.Count}");

            JObject answerOverStep = interaction.Machine_ShowAnswer(new JObject { ["component"] = "Impeller", ["answer"] = "Rotates to add pressure." });
            stepStillHighlighted = electricMotorTr.GetComponentsInChildren<Renderer>()
                .First(r => !r.transform.IsChildOf(terminalBoxTr) && !r.name.EndsWith("_OutlineHalo")).sharedMaterial.renderQueue < 2500;
            AssertCheck("10b. Single Answer Keeps the Procedure Step Part and Card",
                answerOverStep["ok"]?.Value<bool>() == true && stepStillHighlighted && interaction.PinnedCard != null && interaction.ActiveCard != null,
                $"stepStillHighlighted={stepStillHighlighted}, pinnedCard={interaction.PinnedCard != null}, answerCard={interaction.ActiveCard != null}");

            interaction.OnUserSpeaking(true); // next question: the transient answer clears, the step stays
            stepStillHighlighted = electricMotorTr.GetComponentsInChildren<Renderer>()
                .First(r => !r.transform.IsChildOf(terminalBoxTr) && !r.name.EndsWith("_OutlineHalo")).sharedMaterial.renderQueue < 2500;
            AssertCheck("10c. Step Stays After the Answer Clears; Cleared with the Procedure",
                interaction.ActiveCard == null && interaction.PinnedCard != null && stepStillHighlighted && interaction.ActiveTags.Count == 0,
                $"activeCard={interaction.ActiveCard != null}, pinnedCard={interaction.PinnedCard != null}, stepStillHighlighted={stepStillHighlighted}");
            // 11. Marker alignment math: marker on a wall (+Y out of the wall, +Z up), rotated 90° about world Y at (2,1,3).
            var markerPose = new Pose(new Vector3(2f, 1f, 3f), Quaternion.Euler(0f, 90f, 0f));
            var cal = new Arture.Calibration.MachineCalibration { posX = 0.5f, posY = 0.25f, posZ = -1f, rotY = 90f, scale = 1.5f };
            Arture.Calibration.MarkerAlignment.Compose(markerPose, cal, new Vector3(3f, 3f, 3f), out Vector3 alignedPos, out Quaternion alignedRot, out Vector3 alignedScale);
            Vector3 expectedPos = new Vector3(2f, 1f, 3f) + Quaternion.Euler(0f, 90f, 0f) * new Vector3(0.5f, 0.25f, -1f); // = (1, 1.25, 2.5)
            AssertCheck("11. Marker Alignment Math (offset, rotation, scale in the marker frame)",
                Vector3.Distance(alignedPos, expectedPos) < 1e-4f && Vector3.Distance(alignedPos, new Vector3(1f, 1.25f, 2.5f)) < 1e-4f &&
                Quaternion.Angle(alignedRot, Quaternion.Euler(0f, 180f, 0f)) < 0.01f && Vector3.Distance(alignedScale, new Vector3(4.5f, 4.5f, 4.5f)) < 1e-4f,
                $"pos={alignedPos}, rotY={alignedRot.eulerAngles.y:F1}, scale={alignedScale}");

            // 12. Headset touch alignment: three touched points give the same frame as image tracking (+Z up the marker, +X right, +Y toward the viewer).
            bool tpOk = Arture.Calibration.MarkerAlignment.PoseFromThreePoints(new Vector3(1f, 1f, 2f), new Vector3(1f, 1.1f, 2f), new Vector3(1.1f, 1f, 2f), out Pose touched);
            bool collinear = !Arture.Calibration.MarkerAlignment.PoseFromThreePoints(Vector3.zero, new Vector3(0f, 0.2f, 0f), new Vector3(0f, 0.4f, 0f), out _);
            AssertCheck("12. Touch Alignment Pose (wall marker facing the user)",
                tpOk && collinear &&
                Vector3.Distance(touched.rotation * Vector3.forward, Vector3.up) < 1e-4f &&
                Vector3.Distance(touched.rotation * Vector3.right, Vector3.right) < 1e-4f &&
                Vector3.Distance(touched.rotation * Vector3.up, new Vector3(0f, 0f, -1f)) < 1e-4f &&
                Vector3.Distance(touched.position, new Vector3(1f, 1f, 2f)) < 1e-4f,
                $"ok={tpOk}, collinearRejected={collinear}, Z={touched.rotation * Vector3.forward}, X={touched.rotation * Vector3.right}, Y={touched.rotation * Vector3.up}");

            interaction.ClearPinnedFocus();
            AssertCheck("10d. Ending the Procedure Clears the Step",
                interaction.PinnedCard == null && interaction.ActiveRendererStateCount == 0 && interaction.OutlineObjects.Count == 0,
                $"pinnedCard={interaction.PinnedCard != null}, rendererStates={interaction.ActiveRendererStateCount}, outlines={interaction.OutlineObjects.Count}");
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(previewScene);
        }

        // 9. Verify SampleScene Inspector Assignments
        Scene activeScene = SceneManager.GetActiveScene();
        if (activeScene.path == SampleScenePath)
        {
            MachineInteraction sceneInteraction = UnityEngine.Object.FindAnyObjectByType<MachineInteraction>();
            ToolBindings sceneToolBindings = UnityEngine.Object.FindAnyObjectByType<ToolBindings>();
            RealtimeConversationManager sceneConvo = UnityEngine.Object.FindAnyObjectByType<RealtimeConversationManager>();

            bool sceneConfigured = sceneInteraction != null &&
                                   sceneInteraction.ShowCards &&
                                   sceneToolBindings != null;

            AssertCheck("9. SampleScene Inspector Assignments",
                sceneConfigured,
                $"sceneInteraction={sceneInteraction != null}, showCards={sceneInteraction?.ShowCards}, toolBindings={sceneToolBindings != null}, convoManager={sceneConvo != null}");
        }

        logLines.Add($"=== SUMMARY: {passed} Passed, {failed} Failed ===");
        Directory.CreateDirectory("Temp");
        File.WriteAllLines(ReportPath, logLines);
        Debug.Log($"[MachineInteractionValidator] Validation complete: {passed} passed, {failed} failed. Report written to {ReportPath}");
    }
}
