# Chat tools in LIME Harness

Click **Swarm** or **ComfyUI** to send a guided prompt in embedded Chat. The assistant is asked to clarify your goal before using tools. If you already have a draft, LIME asks before including it. Use the adjacent arrow for presets or manual workflows. Standalone DSH is unchanged.

## Projects and drafts

Select a project to group notes, instructions, file paths, pinned conversation excerpts and text drafts. **Add context** copies the instructions and notes into the composer for review. File references are paths only. Use Chat attachments for file contents or **Open folder** to choose a DSH workspace. **Load model** asks before switching to a project's saved Strata model. You can leave the project on **Follow running model**.

LIME keeps these items as plain text in `%LOCALAPPDATA%\StrataDesktopTweaks\studio.json`. Anyone with access to that Windows profile can read them. The library is limited to about 3.5 million characters. Each project keeps up to 12 recent text drafts, up to 64,000 characters each. Turn off **Chat tools → Keep text drafts** to clear those copies. DSH maintains its own sessions.

**Pin visible chat** and **Export Markdown** use the messages currently rendered by DSH. Long chats can have earlier messages outside this view. Branch opens a new draft with up to the last 16,000 characters for review. Edit last prompt copies the visible text into a draft. Retry answer sends a request for a fresh answer in the same session. Use DSH session search for the original history.

## Recovery and voice

LIME checks visible thinking in the active chat for repeating text. Collapsed summaries, hidden reasoning and background tabs can limit detection. Start with **Models → Loop recovery** for engine-level protection. Chat tools defaults to stopping at three repetitions and trying one short follow-up on Strata, with a configurable limit of two. The follow-up is a new prompt. A model can still ignore the request for a final answer. **Answer now** is available while generating. Repeated identical tool failures stop for review. Keep the optional Qwen4 Loop adapter separate from these settings.

Windows dictation asks for microphone access for a single utterance. It needs an installed Windows speech recognizer and puts the transcript in your draft. Read answer uses a locally installed voice. Swarm reads handoffs from visible replies in the active chat. Check the draft and any completed actions before resuming.

## Create and GPU memory

Create lists the 18 most recent supported files in the local ComfyUI output folder. **Remove solid background** saves a transparent PNG by clearing edge-connected pixels similar to the top-left color. Use a plain backdrop. This works without ComfyUI and falls back to Pictures/LIME when the runtime is missing.

In **Settings → Performance & recovery**, Auto can temporarily unload a single LIME-managed Strata model for a direct FLUX or Wan job when estimated free VRAM is low. Manual asks first. Performance keeps the model loaded. LIME attempts to restore the original model after the job when the queue is clear and no other model has taken its place. If a job loses connection, verify the queue before reloading. Jobs started in an external editor or through a chat tool may require manual memory management.

## Edit an existing image

1. Open the **ComfyUI** dropdown and select **Edit an image**.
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

## Sidebar

Click the green panel icon at the top left to expand navigation. Hovering keeps the compact rail in place. Move away for two seconds to close it. Coming back before the timer expires keeps it open. The timer pauses during a drag or while using a menu or folder picker.

## Swarm

Load one Strata model, select the running model in embedded Chat and click **Swarm**. Describe your task when asked. You can also type `/swarm <task>`. Use the arrow beside **Swarm** to open the panel without sending anything. Choose automatic editing, read-only planning or debugging. These modes give the model instructions. DSH still controls workspace permissions and tool approvals.

1. The Coordinator inspects the project and assigns one to five specialists to the task. For example, a change to a toolbar might need a UI Editor and a Button Programmer.
2. Each specialist works alone, then sends a report back to the Coordinator. The active bee bobs in its cell. Resting bees show a small Z. Arrows show who passed work to whom. **Handoff history** records local turn start times. Hover over a row for its model.
3. The Reviewer checks the results. If changes are needed, the Coordinator assigns a correction and sends the result through review again. The Coordinator gives the final response after approval. After two unsuccessful correction rounds it reports unresolved issues.

### Choose a model for a bee

By default everyone uses the Strata model loaded when the run began. For a custom setup, open the arrow beside **Swarm** and expand **Bee models**. You can set the Coordinator and Reviewer here. Check **Choose models before work** and click **Ask in chat**. When the Coordinator forms the team, assign any specialist a different installed model and click **Start work**. That checkbox also pauses for correction assignments. Specialist choices reset on the next run.

LIME asks before switching to a new alternate model. It unloads the current model and waits for the next one to be ready. This can take time. Unassigned bees use the starting model. LIME restores it after a normal finish. If you stop during a switch or a load fails, check **Models** before continuing. The starting model may need to be loaded again.

### Stop or inspect a run

Each bee uses a separate DSH turn in the same conversation and shares the chat history, workspace and approvals. The Reviewer can use the same model as the specialists. Review the evidence and test important changes yourself. Models must follow the requested handoff format. LIME stops on a missing or invalid handoff, a changed conversation or a conflicting draft. A question from the Coordinator during planning waits for your reply.

Closing the graph leaves the run active. On small screens, click back in Chat to minimize the panel and click the status strip to reopen it. Use **Stop Swarm** to end the sequence. Stopping leaves completed edits in place. The optional standalone `/lime-swarm` skill runs separately from the embedded Chat controls.
