# Chat tools in LIME Harness

The **New**, **Folder**, **Swarm**, and **ComfyUI** controls appear above the conversation in LIME’s embedded DSH window using native DSH theme tokens. Clicking **Swarm** or **ComfyUI** (or typing `/swarm` / `/comfyui`) starts an interactive chat kickoff right away so the AI asks what you want to swarm or create; click the attached `▾` button beside either control to open its visual drawer. Standalone DSH is unchanged.

## Edit an existing image

1. Open **ComfyUI** and select **Edit an image**.
2. Select **Choose image or previous output** or click **Use** beside a recent local image. Check the filename and preview.
3. Describe the desired result. Start near 20–35% change strength for a subtle edit.
4. Choose **Run workflow** and confirm the source and operation. The job goes directly to the local ComfyUI queue.

FLUX Schnell encodes the source through the VAE and samples from that latent. Changes can affect the whole frame. Use a masked inpainting workflow in **Full editor** to restrict changes to a region. Rotate, mirror and Lanczos resize use pixel operations without diffusion.

LIME copies inputs to ComfyUI under unique names. Its direct workflows save new files under the ComfyUI output directory in the LIME subfolder. Originals are preserved. These jobs share GPU memory with Strata. If memory is tight, unload Strata before running a large job.

## Video

**Slideshow** takes 2–12 images in the displayed order, fits them to the first frame and writes an MP4 at one frame per second. No video model is needed.

**Image to video** and **Text to video** use the local Wan 2.1 graph at 16 fps. The installed ComfyUI server must list the exact files below. LIME checks before sending inputs. It never automatically downloads weights or switches to a cloud provider.

| ComfyUI model directory | File | Workflow |
| --- | --- | --- |
| diffusion_models | wan2.1_i2v_480p_14B_fp16.safetensors | Image to video |
| diffusion_models | wan2.1_t2v_1.3B_fp16.safetensors | Text to video |
| text_encoders | umt5_xxl_fp8_e4m3fn_scaled.safetensors | Both |
| vae | wan_2.1_vae.safetensors | Both |
| clip_vision | clip_vision_h.safetensors | Image to video |

## Other workflows

Use **Full editor** for other models, node graphs and templates. **Back to chat** preserves the editor in the current LIME session. To ask the bridge to reuse a graph, run it in the editor first, then select **Reuse last workflow** and **Add to chat**. Check your draft before sending. The bridge selects the most recently executed local graph across clients. Unsaved canvas changes do not count.

## Swarm (Sequential Local-GPU Pipeline)

LIME Swarm is purpose-built for **single-GPU local PCs**. Instead of spawning parallel subagents that contend for local GPU memory and KV cache, it runs **strictly one role at a time in sequence** with full Coordinator authority and explicit handoffs between specialist passes.

1. Open **Swarm** (or type `/swarm` in Chat) and choose a **Swarm mode**:
   - **Full Build Swarm**: `Coordinator → Planner → Builder → Reviewer → Coordinator`
   - **Plan & Review (Read-Only)**: `Coordinator → Planner → Reviewer → Coordinator` (no file edits)
   - **Debug & Fix Swarm**: `Coordinator → Investigator → Fixer → Verifier → Coordinator`
2. Write your task and click **Add plan to chat** (or type `/swarm <your task>` and press Enter to insert the selected sequential plan automatically), review the draft, and send. This works independently of the optional `/lime-swarm` skill.

Each pass uses clearly marked role headings (`### [Coordinator — Scope]`, `### [Planner]`, `### [Builder]`, `### [Reviewer — Risks & Verification]`, `### [Coordinator — Final Summary]`, or the Debug roles) so concrete findings flow forward cleanly and any issues flagged during review are fixed and verified by the Coordinator. Role boundaries are prompt instructions, not OS-level isolation.

The vertical pipeline diagram highlights completed and active role passes live as headings appear in the conversation, and **Swarm & DSH activity** shows sequential progress alongside any DSH tool-call counters (**Show turn details** jumps to the latest visible turn).
