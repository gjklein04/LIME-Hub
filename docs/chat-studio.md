# Chat tools in LIME Harness

**Hub** shows startup progress and live system usage. Choose a model there, edit the running model or open Hardware for more details. GPU metrics depend on the installed driver. Use **Settings → Open DeepSeek Harness on launch** to control automatic startup.

DeepSeek Harness runs in a separate WebView2 window using the LIME-managed DSH runtime. Closing the window hides it and returns to the Hub. **Open DeepSeek Harness** brings it back without reloading. Exiting LIME shuts down its managed services.

## Knowledge and design

Click **Swarm**, **ComfyUI** or **Enhance** to enable the tool and open its settings. Its button turns green and stays green when you close the panel. Click the button again to reopen settings. Opening settings leaves your draft intact. Press Enter or click Send in chat. LIME applies your active tools to the message together. With nothing selected, your message follows the normal DSH path.

Use **Remove from chat** in the panel header to turn the tool off. If Swarm is working, LIME asks before stopping it. Removing a tool leaves the other tools and saved Swarm history intact. When Swarm and ComfyUI are both on, the Coordinator can assign requested media work to a specialist using the local bridge.

Open **Knowledge** and check one or more guides. **Preview** displays a guide. The Knowledge button turns green while guides or excerpts are active. Uncheck individual selections in the same panel or choose **Remove from chat** there to clear all checked guides and excerpts. Send attachments separately in the same conversation.

Choices are stored locally in the project library under the DSH chat ID. They survive a restart. Other chats in the same folder have independent selections. The research topic is temporary. Project excerpts refer to local source locations, and removing a source clears affected selections. Clearing a selection leaves past messages and their context in the conversation.

Under **Automatic guides & design style**, settings belong to the displayed LIME project. New Swarms keep their original settings when you resume them.

- **Auto** matches up to two offline guides to the brief or current assignment using keywords. It adds short, task-specific guidance to Swarm and Enhance.
- **Thorough** includes more guidance and asks the Reviewer to challenge the first result using another edge case or user path. A second approval is required before the Coordinator finishes. Linked HTML checks also use a 320 px viewport. Expect more model time.
- **Off** disables automatic guide text in Swarm and Enhance. Existing tests and normal review still run.

For visual tasks, choose **Follow the project**, **Editorial**, **Technical** or **Playful**. The palette previews a direction. Existing brand requirements and your request take priority. For example, try a technical flight dashboard and ask for a map that stays readable on a phone.

The bundle includes five guides covering graphic design, interface design, game art and motion, engineering, and research. LIME-managed DSH can discover them as skills with its default skill settings. If you already configured a custom bundled skill directory, LIME leaves it in place. The guides provide working methods. They do not update model weights, download current facts or give a text-only model vision.

## AI research

Check **Research and evidence** to have your chat model plan up to four distinct factual questions from the first line of your prompt. For a flight simulator it might check lift equations and units, which aircraft to model, and that aircraft’s landing gear limits. Questions depend on the task and model. A simple acknowledgment may need no searches.

LIME uses up to 220 characters and skips short acknowledgments and some sensitive patterns. Uncheck **Research and evidence** before sending to turn it off for this chat. The model receives the topic through your active DSH provider. The Free Search plugin sends generated questions to the search engines configured in that plugin. Keep sensitive information out. LIME does not attach project excerpts, Swarm instructions or chat history to the planning request.

DSH runs the plugin’s built-in research tool at depth 5, one question at a time. LIME deduplicates source URLs and gives the model up to two excerpts per question, with instructions to cross-check details, cite sources and flag uncertainty. Expand the turn's injected context to inspect the evidence. Check consequential facts against the original sources.

If **Research paused** appears, check **Extensions → DSH Free Web Search**, its research tool setting, and Offline Mode. LIME skips research while unavailable. It does not enable the plugin or switch to another provider. Search failures or denied calls can leave partial results. Automatic offline guides in Swarm and Enhance do not activate web research.

### Local references

Expand **Project notes & reference files**. Import up to four UTF-8 Markdown or text files per project, up to 128 KB each. A copy is stored as plain text in the local project library. Use trusted documents and avoid secrets. Remove and reimport a file to update its copy.

Type keywords or reopen the panel with a draft. LIME matches distinct words against notes and document excerpts and shows up to three results with source lines for imported files. Read the preview and check **Include these excerpts** to attach just those passages. Changing the search results clears the check. Removing a file leaves the original, previous messages and drafts intact.

## Enhance a prompt

Enable **Enhance** to have the current DSH model refine your request into a short task brief when you send it. LIME keeps the original message visible. The extra model call can add latency. A failed enhancement leaves the original message in place. The brief is separate from web research and automatic Swarm handoffs do not trigger new enhancement calls.

For an optional interactive draft, open **Enhance** and use the prompt editor. **Ask me questions** uses the running Strata model to clarify your goal. Answer the questions that matter and choose **Build detailed prompt**. Review the result, then choose **Use in Chat** to replace your draft or **Copy** to keep both versions. You decide when to send. **Offline template** works without a loaded model. The manual editor sends the brief, answers and any matching built-in guidance to local Strata. It cannot inspect project files.

## Permissions and approval

Use the **access selector below the Chat draft** for this conversation. DSH applies its configured default to new sessions. Change **Default session permission** in DSH settings for future chats. LIME reads the active selector, including after a restart. It leaves the DSH profile and confirmation dialogs intact.

| DSH selection | Swarm behavior |
| --- | --- |
| Workspace Write | The standard default. Bees work in the workspace. DSH can still request approval for other actions. |
| Read Only | Planning only. Switching to this during editing stops the run. Change access before resuming edits. |
| Auto review | DSH uses its experimental tool review when supported and may ask you about denied actions. |
| Full access | DSH permits broader file and command access. Swarm also continues past the usual eight-assignment pause. Use this only with trusted work. |

**Chat tools → Project testing & changes → Changes → Auto-approve after review** is on by default for each LIME project. Turn it off for manual file review. This controls LIME’s record of edits already written to disk. DSH decides which tools can run. LIME never accepts a permission dialog on your behalf.

For linked projects with a recognized writable mode, LIME marks the current run’s files approved after the Reviewer passes, enabled checks succeed and the Coordinator finishes. Stopped runs, unresolved failures, edits still pending from earlier runs, unknown permission modes and files changed again since recording stay manual. **Undo file** remains available on auto-approved files until the comparison is dismissed, replaced or cleared. Explicit model choices, model switch confirmations and DSH prompts still apply.

## Project testing and changes

1. Open your project in DSH. Under **Chat tools → Project testing & changes**, use **Link folder** to select the same trusted project directory. This grants access to local files for the current Chat page. It does not switch DSH workspaces. Link before starting Swarm.
2. Select an HTML page and device size. The preview scales to fit and refreshes after local saves. Turn off **Live reload** to keep the current view. The frame runs local scripts. It limits network access, forms, storage and navigation. Use trusted projects with local dependencies. A build or development server may still be needed for source projects.
3. **Send issue to Swarm** includes your description, the page and viewport, up to five recent click targets and five errors. Check for private data before sending. The Coordinator starts a new task.
4. **Test results → Run checks** runs desktop and phone previews. LIME checks for startup errors, missing resources, blank content, missing link targets and horizontal overflow. For visible text with a solid background it samples contrast and flags potentially clipped controls. These are findings for the Reviewer to confirm. Text over photographs, gradients and canvas art needs visual inspection. Each size has a nine-second timeout. Keep **Run during review** on to repeat these checks before Swarm approves the selected page. Failures go back to the Coordinator for up to two correction rounds, even if the Reviewer says the page passed. Read-only plans skip automatic launches.
5. **Changes** shows supported files added, changed or deleted during specialist turns. Click a filename to compare versions. After Swarm stops, **Approve** keeps a pending file and **Undo file** restores the earlier copy or removes a new file after confirmation. Edits have already been written to disk. Newer edits block undo. Manual edits during a turn can appear under the bee’s name. Keep a separate backup.

For a functional test, expose a function in the page. It may return a promise. Throw an error or return false on failure. For example, a counter with a reset button could use this check.

```js
window.limeTest = async () => {
  document.querySelector('#increment').click()
  if (document.querySelector('#count').textContent !== '1') throw Error('Increment failed')
  document.querySelector('#reset').click()
  if (document.querySelector('#count').textContent !== '0') throw Error('Reset failed')
}
```

Without a hook, the results indicate that functionality still needs checking. For other applications the Reviewer is asked to run local tests and the finished application with DSH tools, subject to permissions and the available runtime. Read the reported evidence before relying on results.

Comparisons and undo copies stay in memory until Chat reloads or you link another folder. The tracker covers common source and image formats up to 2 MiB per file, 5,000 files and 48 MiB per snapshot. It skips dotfiles, links and common dependency folders. Large text and binary files show size and checksum. PNG, JPEG, GIF and WebP files also show before and after images.

## GPU queue

Chat, Swarm, Enhance and direct ComfyUI workflows in the DSH toolbar wait their turn. Click a waiting item to cancel it. Swarm holds its place between handoffs, including while waiting for an answer. A chat message queued during Swarm waits for successful completion. If you stop early, check your draft. Wait for the GPU before sending attachments. Waiting jobs belong to this Chat page and clear on reload. Jobs launched in other programs or through DSH tools use their own scheduling.

## Projects and drafts

Open **Chat tools** in the upper right. Under **Workspace**, choose **Open folder** to select a DSH workspace or **Projects** to manage saved context. The back arrow in Projects returns to Chat tools.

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

1. Click **ComfyUI** and select **Edit an image**.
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

Click the green panel icon at the top left to expand navigation. Hovering keeps the compact rail in place. Move away for 300 milliseconds to close it. Coming back before the timer expires keeps it open. The timer pauses during a drag or while using a menu or folder picker.

## Swarm

Load one Strata model, select the running model in DeepSeek Harness and click **Swarm**. Send your task in chat. You can also type `/swarm <task>`. Choose automatic editing, read-only planning or debugging. These modes give the model instructions. DSH still controls workspace permissions and tool approvals.

1. The Coordinator starts alone. It inspects the project and can plan up to six assignments at once, in dependency order. For a small task it may choose a single specialist. Expand **Up next** to see the queue. Later decisions can add more specialists or reuse a bee.
2. After each report, the Coordinator checks the result and decides what to do next. For an HTML flight simulator, it might create a Flight Physics bee to calculate altitude and roll. Once the flight data is available, a WebGL Renderer could use it to draw the horizon. These are example choices. Each project starts with an empty team.
3. The Coordinator requests a Reviewer when it has integrated the work. If the Reviewer finds the horizon tilts the wrong way, the Coordinator can bring back the WebGL Renderer. Returning bees receive a fresh brief and an excerpt of their previous report. After approval the Coordinator summarizes the combined results. After two unsuccessful correction rounds it reports unresolved issues.

A specialist’s reply without the expected report marker goes back to the Coordinator as unverified information. If the Coordinator tries to skip queued work without providing evidence or a handoff from the Coordinator or Reviewer is malformed, LIME requests one corrected response. If that fails, check the last reply in Chat before resuming. LIME never treats ordinary prose as approval.

Each bee has its own color. The working bee bobs and the resting bees show a small Z. The arrows follow handoffs. There is no fixed team size. Browse six bees at a time around the Coordinator with the arrow buttons. The graph follows the next handoff automatically. Expand **Handoff history** to inspect the tasks and reports. Hover over an entry for the model.

Outside Full access, the panel pauses before the next assignment after each group of eight. Click **Continue** to keep the same team working. This limits unattended work on a local PC. Review assignments count toward this checkpoint. Model context and available memory still limit long runs.

### Resume work

Reopen the same project and DSH chat. Click **Swarm**, expand **Resume Swarm** and click **Resume**. After restarting, reopen the original DSH workspace and link the same folder again if you used project testing. The Coordinator checks the workspace against the saved goal, assignments, queued tasks, reports and recent checks before assigning further work. You may need to approve model switches again. After a successful run choose **View history**.

Switching chats stops automatic handoffs and keeps the previous chat’s save. Two chats in the same folder can have different bees, goals and progress. If a browser test is still running, the panel shows its activity. If a draft prevents the next handoff, save or clear it and click **Continue**.

Older saves with a chat ID appear in the original chat. For an older save without an ID, open its intended chat and choose **Chat tools → Projects → Attach earlier Swarm to this chat**. Confirm the goal before attaching it.

LIME saves the latest run for each chat within each LIME project in plain text in `studio.json` alongside drafts and notes. Reports are limited to 24,000 characters each. The library size limit still applies. Use **Delete save** to clear one run or turn off **Save Swarm progress on this PC** in Chat tools to clear all runs. DSH messages, local files, pending approvals and live processes are separate.

### Choose a model for a bee

By default everyone uses the Strata model loaded when the run began. Click **Swarm** and expand **Bee models** to set the Coordinator model. Check **Choose models before work** before sending your task to pause as each new bee appears, including the Reviewer. Select an installed model or keep the default, then click **Start work**. Returning bees keep their selection. The team, its reports and its specialist model choices belong to one run. Starting a new Swarm clears them from the panel.

LIME asks before switching to a new alternate model. It unloads the current model and waits for the next one to be ready. This can take time. Unassigned bees use the starting model. LIME restores it after a normal finish. If you stop during a switch or a load fails, check **Models** before continuing. The starting model may need to be loaded again.

### Stop or inspect a run

Each bee uses a separate DSH turn in the same conversation and shares the chat history, workspace and approvals. The Reviewer can use the same model as the specialists. Review the evidence and test important changes yourself. Models must follow the requested handoff format. LIME stops on a missing or ambiguous handoff, a repeated specialist brief, an empty report, a changed conversation or a conflicting draft. A question from the Coordinator during planning waits for your reply.

Closing the graph leaves the run active. On small screens, click back in Chat to minimize the panel and click the status strip to reopen it. Use **Stop Swarm** to end the sequence. Stopping leaves completed edits in place. The optional standalone `/lime-swarm` skill runs separately from the embedded Chat controls.
