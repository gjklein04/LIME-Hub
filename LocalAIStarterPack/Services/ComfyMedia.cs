using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LocalAIStarterPack.Services;

// API-format graphs use only built-in ComfyUI nodes. No model or node downloads.
internal static class ComfyMedia
{
    internal static IEnumerable<(string Folder,string Name,string Url,int Gb)> Models(string mode)
    {
        const string root = "https://huggingface.co/Comfy-Org/Wan_2.1_ComfyUI_repackaged/resolve/main/split_files/";
        if (mode == "edit")
            yield return ("checkpoints","flux1-schnell-fp8.safetensors",AppInstallerService.FluxSchnellFp8ModelUrl,17);
        if (mode is not ("i2v" or "t2v")) yield break;
        var unet = mode == "i2v" ? "wan2.1_i2v_480p_14B_fp16.safetensors" : "wan2.1_t2v_1.3B_fp16.safetensors";
        yield return ("diffusion_models",unet,root+"diffusion_models/"+unet,mode == "i2v" ? 30 : 3);
        const string encoder = "umt5_xxl_fp8_e4m3fn_scaled.safetensors";
        yield return ("text_encoders",encoder,root+"text_encoders/"+encoder,7);
        yield return ("vae","wan_2.1_vae.safetensors",root+"vae/wan_2.1_vae.safetensors",1);
        if (mode == "i2v") yield return ("clip_vision","clip_vision_h.safetensors",root+"clip_vision/clip_vision_h.safetensors",2);
    }

    internal static async Task ValidateWeightsAsync(string path)
    {
        await using var file = File.OpenRead(path);
        var size = new byte[8];
        await file.ReadExactlyAsync(size);
        long length = BitConverter.ToInt64(size);
        if (length is < 2 or > 100_000_000) throw new InvalidDataException("Invalid safetensors header.");
        var bytes = new byte[length];
        await file.ReadExactlyAsync(bytes);
        using var header = JsonDocument.Parse(bytes);
        long last = header.RootElement.EnumerateObject().Where(t => t.Name != "__metadata__")
            .Max(t => t.Value.GetProperty("data_offsets")[1].GetInt64());
        if (last != file.Length - file.Position) throw new InvalidDataException("The model download is incomplete.");
    }
    private static readonly HttpClient Client = new(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(40) };

    internal static Dictionary<string, object> Graph(string mode, string prompt, string[] files,
        double strength, int frames, string checkpoint)
    {
        if (mode is not ("edit" or "i2v" or "t2v" or "slides" or "upscale" or "rotate" or "mirror"))
            throw new ArgumentException("Unknown media operation.");
        if (mode == "slides" ? files.Length is < 2 or > 12 : files.Length != (mode == "t2v" ? 0 : 1))
            throw new ArgumentException("Select one source image, or 2–12 images for a slideshow.");
        var graph = new Dictionary<string, object>();
        object[] Add(string id, string type, object inputs)
        {
            graph.Add(id, new { class_type = type, inputs });
            return [id, 0];
        }
        object[] Port(object[] node, int index) => [node[0], index];
        void SaveVideo(object[] images, int fps)
        {
            var video = Add("80", "CreateVideo", new { images, fps });
            Add("81", "SaveVideo", new { video, filename_prefix = "LIME/video", format = "mp4", codec = "auto" });
        }
        void SaveImage(object[] images) =>
            Add("82", "SaveImage", new { images, filename_prefix = "LIME/edit" });
        object[] Load(int i) => Add((100+i).ToString(), "LoadImage", new { image = files[i] });
        if (mode == "slides")
        {
            var batch = Add("200", "ImageScaleToTotalPixels", new { image = Load(0), megapixels = 0.8,
                resolution_steps = 16, upscale_method = "lanczos" });
            for (int i = 1; i < files.Length; i++)
                batch = Add((200+i).ToString(), "ImageBatch", new { image1 = batch, image2 = Load(i) });
            SaveVideo(batch, 1);
            return graph;
        }
        if (mode is "upscale" or "rotate" or "mirror")
        {
            var image = Load(0);
            SaveImage(mode switch
            {
                "rotate" => Add("12", "ImageRotate", new { image, rotation = "90 degrees" }),
                "mirror" => Add("12", "ImageFlip", new { image, flip_method = "y-axis: horizontally" }),
                _ => Add("12", "ImageScaleBy", new { image, upscale_method = "lanczos", scale_by = 2 })
            });
            return graph;
        }
        if (string.IsNullOrWhiteSpace(prompt)) throw new ArgumentException("Describe the desired result.");
        bool edit = mode == "edit", animate = mode == "i2v";
        object[] model, clip, vae;
        if (edit)
        {
            model = Add("1", "CheckpointLoaderSimple", new { ckpt_name = checkpoint });
            clip = Port(model, 1);
            vae = Port(model, 2);
        }
        else
        {
            var unet = Add("1", "UNETLoader", new { unet_name = animate ?
                "wan2.1_i2v_480p_14B_fp16.safetensors" : "wan2.1_t2v_1.3B_fp16.safetensors", weight_dtype = "default" });
            model = Add("2", "ModelSamplingSD3", new { model = unet, shift = 8 });
            clip = Add("3", "CLIPLoader", new { clip_name = "umt5_xxl_fp8_e4m3fn_scaled.safetensors", type = "wan", device = "default" });
            vae = Add("4", "VAELoader", new { vae_name = "wan_2.1_vae.safetensors" });
        }
        var positive = Add("5", "CLIPTextEncode", new { clip, text = prompt });
        var negative = Add("6", "CLIPTextEncode", new { clip, text = "" });
        object[] latent;
        int length = Math.Clamp(frames / 4, 2, 20) * 4 + 1;
        if (edit)
            latent = Add("7", "VAEEncode", new { pixels = Load(0), vae });
        else if (animate)
        {
            var image = Load(0);
            var vision = Add("8", "CLIPVisionLoader", new { clip_name = "clip_vision_h.safetensors" });
            var features = Add("9", "CLIPVisionEncode", new { clip_vision = vision, image, crop = "none" });
            var condition = Add("7", "WanImageToVideo", new { positive, negative, vae, width = 512, height = 512,
                length, batch_size = 1, start_image = image, clip_vision_output = features });
            positive = condition;
            negative = Port(condition, 1);
            latent = Port(condition, 2);
        }
        else latent = Add("7", "EmptyHunyuanLatentVideo", new { width = 832, height = 480, length, batch_size = 1 });
        var samples = Add("10", "KSampler", new { model, positive, negative, latent_image = latent,
            seed = Random.Shared.NextInt64(1L << 48), steps = edit ? 6 : animate ? 20 : 30,
            cfg = edit ? 1 : 6, sampler_name = edit ? "euler" : "uni_pc", scheduler = "simple",
            denoise = edit ? Math.Clamp(strength, 0.05, 0.90) : 1.0 });
        var decoded = Add("11", "VAEDecode", new { samples, vae });
        if (edit) SaveImage(decoded); else SaveVideo(decoded, 16);
        return graph;
    }

    public static async Task<string> QueueAsync(string origin, string mode, string prompt,
        string[] paths, double strength, int frames)
    {
        string[] names = paths.Select((path,i) => $"lime_{Guid.NewGuid():N}_{i}{Path.GetExtension(path)}").ToArray();
        var graph = Graph(mode, prompt, names, strength, frames, "flux1-schnell-fp8.safetensors");
        var missing = new HashSet<string>();
        var checkedTypes = new HashSet<string>();
        foreach (var node in JsonSerializer.SerializeToElement(graph).EnumerateObject())
        {
            var type = node.Value.GetProperty("class_type").GetString()!;
            if (!checkedTypes.Add(type)) continue;
            var info = await Client.GetFromJsonAsync<JsonObject>($"{origin}/object_info/{type}");
            if (info?[type] is not { } schema) { missing.Add(type); continue; }
            foreach (var input in node.Value.GetProperty("inputs").EnumerateObject())
            {
                if (!input.Name.EndsWith("_name", StringComparison.Ordinal)) continue;
                var name = input.Value.GetString()!;
                var field = schema["input"]?["required"]?[input.Name] as JsonArray;
                var choices = field?[0] as JsonArray ?? (field?.Count > 1 ? field[1]?["options"] as JsonArray : null);
                if (choices != null && !choices.Any(x => x?.GetValue<string>() == name)) missing.Add(name);
            }
        }
        if (missing.Count != 0) throw new InvalidOperationException("Missing in ComfyUI: " + string.Join(", ",missing) +
            ". Install these or select a compatible workflow in the editor.");
        for (int i=0; i<paths.Length; i++)
        {
            using var form = new MultipartFormDataContent();
            form.Add(new StreamContent(File.OpenRead(paths[i])), "image", names[i]);
            using var upload = await Client.PostAsync(origin + "/upload/image", form);
            upload.EnsureSuccessStatusCode();
            var uploaded = await upload.Content.ReadFromJsonAsync<JsonObject>();
            if (uploaded?["name"]?.GetValue<string>() != names[i]) throw new IOException("Unexpected image upload name.");
        }
        using var response = await Client.PostAsJsonAsync(origin + "/prompt", new { prompt = graph });
        var result = await response.Content.ReadFromJsonAsync<JsonObject>();
        if (result?["prompt_id"]?.GetValue<string>() is { } id) return id;
        throw new InvalidOperationException(result?["error"]?["message"]?.GetValue<string>() ?? "ComfyUI rejected the graph.");
    }
}
