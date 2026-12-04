using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace GKRStudio.Core;

/// <summary>
/// Offline background removal with the IS-Net general-use model (Apache-2.0, from the DIS project, ONNX build of rembg).
/// The model (~179 MB) is downloaded once on first use, checked against its SHA-256 and kept next to the language packs.
/// Image decoding/encoding is platform code (ImageTools.ReadPixelsAsync / WritePngAsync, straight — not premultiplied — BGRA).
/// </summary>
public static class BackgroundRemover
{
    private const string FileName = "isnet-general-use.onnx";
    private const string Sha256 = "60920e99c45464f2ba57bee2ad08c919a52bbf852739e96947fbb4358c0d964a";
    public const int SizeMb = 179;
    private static readonly string[] Urls =
    [
        "https://github.com/gokerbekir66/gkr-forge/releases/download/models-1/" + FileName,
        "https://github.com/danielgatis/rembg/releases/download/v0.0.0/" + FileName,
    ];
    private const int Side = 1024; // model input is 1024 × 1024

    public static string ModelPath => Path.Combine(Path.GetDirectoryName(LanguagePacks.Root)!, "models", FileName);
    public static bool Installed => File.Exists(ModelPath);

    public static string DownloadNotice =>
        L.F("Arka plan silici bir kez yapay zekâ modeli indirir (~{0} MB). Sonra internetsiz çalışır. Devam edilsin mi?", SizeMb);

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(30) };
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static InferenceSession? session;

    /// <summary>Removes the background of one image and writes a transparent PNG next to it.</summary>
    public static async Task<string> RunAsync(string input, Action<double> frac, Action<string> log, CancellationToken ct)
    {
        await EnsureModelAsync(f => frac(f * 0.6), log, ct);
        frac(0.6);
        var (w, h, bgra) = await ImageTools.ReadPixelsAsync(input);
        ct.ThrowIfCancellationRequested();
        log(L.T("Arka plan ayrılıyor…"));
        byte[] alpha = await Task.Run(() => Mask(w, h, bgra), ct);
        frac(0.95);
        for (int i = 0; i < w * h; i++) bgra[i * 4 + 3] = (byte)(alpha[i] * bgra[i * 4 + 3] / 255); // straight BGRA; keeps existing transparency
        string output = OutputPaths.Beside(input, "png", "(arka plan yok)");
        await ImageTools.WritePngAsync(w, h, bgra, output);
        frac(1);
        return output;
    }

    private static async Task EnsureModelAsync(Action<double> frac, Action<string> log, CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        try
        {
            if (Installed) return;
            Directory.CreateDirectory(Path.GetDirectoryName(ModelPath)!);
            log(L.F("Arka plan silici modeli indiriliyor (~{0} MB)…", SizeMb));
            string part = ModelPath + ".part";
            Exception? last = null;
            foreach (string url in Urls)
            {
                try
                {
                    using (var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct))
                    {
                        response.EnsureSuccessStatusCode();
                        long total = response.Content.Headers.ContentLength ?? SizeMb * 1_000_000L, done = 0;
                        await using var src = await response.Content.ReadAsStreamAsync(ct);
                        await using var dst = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, true);
                        var buffer = new byte[1 << 16];
                        int read, lastPct = -1;
                        while ((read = await src.ReadAsync(buffer, ct)) > 0)
                        {
                            await dst.WriteAsync(buffer.AsMemory(0, read), ct);
                            done += read;
                            frac(Math.Min(0.99, (double)done / total));
                            int pct = (int)(done * 100 / total);
                            if (pct / 10 != lastPct / 10) { lastPct = pct; log($"  {pct}%"); }
                        }
                    }
                    string hash;
                    await using (var check = File.OpenRead(part)) hash = Convert.ToHexString(await SHA256.HashDataAsync(check, ct)).ToLowerInvariant();
                    if (hash != Sha256) throw new InvalidDataException(L.T("İndirilen model doğrulanamadı (SHA-256)."));
                    File.Move(part, ModelPath, overwrite: true);
                    log(L.T("Model hazır."));
                    return;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    last = ex;
                    try { File.Delete(part); } catch { }
                }
            }
            throw new InvalidOperationException(L.T("Arka plan silici modeli indirilemedi: ") + last?.Message, last);
        }
        finally { Gate.Release(); }
    }

    /// <summary>Foreground alpha (0–255) for every pixel of a BGRA image.</summary>
    private static byte[] Mask(int w, int h, byte[] bgra)
    {
        session ??= new InferenceSession(ModelPath, new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL });

        // stretch to 1024 × 1024 (bilinear), RGB in [0,1] minus 0.5 (the model's normalisation: mean 0.5, std 1)
        var input = new DenseTensor<float>([1, 3, Side, Side]);
        for (int y = 0; y < Side; y++)
        {
            double sy = Math.Clamp((y + 0.5) * h / Side - 0.5, 0, h - 1);
            int y0 = (int)sy, y1 = Math.Min(y0 + 1, h - 1); double fy = sy - y0;
            for (int x = 0; x < Side; x++)
            {
                double sx = Math.Clamp((x + 0.5) * w / Side - 0.5, 0, w - 1);
                int x0 = (int)sx, x1 = Math.Min(x0 + 1, w - 1); double fx = sx - x0;
                for (int c = 0; c < 3; c++)
                {
                    int ch = 2 - c; // BGRA → R, G, B
                    double v = (bgra[(y0 * w + x0) * 4 + ch] * (1 - fx) + bgra[(y0 * w + x1) * 4 + ch] * fx) * (1 - fy)
                             + (bgra[(y1 * w + x0) * 4 + ch] * (1 - fx) + bgra[(y1 * w + x1) * 4 + ch] * fx) * fy;
                    input[0, c, y, x] = (float)(v / 255.0 - 0.5);
                }
            }
        }
        string name = session.InputMetadata.Keys.First();
        using var results = session.Run([NamedOnnxValue.CreateFromTensor(name, input)]);
        float[] pred = results.First().AsTensor<float>().ToArray(); // [1, 1, 1024, 1024]

        float min = float.MaxValue, max = float.MinValue;
        foreach (float v in pred) { if (v < min) min = v; if (v > max) max = v; }
        float range = Math.Max(1e-6f, max - min);

        // back to the image size (bilinear)
        var alpha = new byte[w * h];
        for (int y = 0; y < h; y++)
        {
            double sy = Math.Clamp((y + 0.5) * Side / h - 0.5, 0, Side - 1);
            int y0 = (int)sy, y1 = Math.Min(y0 + 1, Side - 1); double fy = sy - y0;
            for (int x = 0; x < w; x++)
            {
                double sx = Math.Clamp((x + 0.5) * Side / w - 0.5, 0, Side - 1);
                int x0 = (int)sx, x1 = Math.Min(x0 + 1, Side - 1); double fx = sx - x0;
                double v = (pred[y0 * Side + x0] * (1 - fx) + pred[y0 * Side + x1] * fx) * (1 - fy)
                         + (pred[y1 * Side + x0] * (1 - fx) + pred[y1 * Side + x1] * fx) * fy;
                alpha[y * w + x] = (byte)Math.Clamp(Math.Round((v - min) / range * 255), 0, 255);
            }
        }
        return alpha;
    }
}
