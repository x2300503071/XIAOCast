using UnityEngine;
using UnityEngine.UI;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.IO;

public class WirelessCastService : MonoBehaviour
{
    [Header("服务设置")]
    public int httpPort = 4030;
    public int videoPort = 8081;

    [Header("画面设置")]
    public Camera captureCamera;        // 要捕获的相机
    public int captureWidth = 1080;
    public int captureHeight = 1920;

    public Text text;

    private HttpListener httpListener;
    private Thread httpThread;
    private bool isRunning = false;
    private Texture2D screenTexture;
    private byte[] currentFrameData;

    private void Start()
    {
        CastStart();
    }

    public void CastStart()
    {
        screenTexture = new Texture2D(captureWidth, captureHeight, TextureFormat.RGBA32, false);
        StartCastService();
    }

    void StartCastService()
    {
        // 启动 HTTP 服务
        StartHttpServer();

        // 启动视频捕获
        StartCoroutine(CaptureAndBroadcast());

        string localIP = GetLocalIPAddress();
        Debug.Log($"投屏服务已启动: http://{localIP}:{httpPort}");
        text.text = $"投屏服务已启动: http://{localIP}:{httpPort}";
    }

    void StartHttpServer()
    {
        httpListener = new HttpListener();
        httpListener.Prefixes.Add($"http://*:{httpPort}/");
        httpListener.Start();
        isRunning = true;

        httpThread = new Thread(HandleHttpRequests);
        httpThread.Start();
    }

    void HandleHttpRequests()
    {
        while (isRunning)
        {
            try
            {
                HttpListenerContext context = httpListener.GetContext();
                ProcessRequest(context);
            }
            catch { }
        }
    }

    void ProcessRequest(HttpListenerContext context)
    {
        string path = context.Request.Url.AbsolutePath;

        if (path == "/" || path == "/index.html")
        {
            ServeHtmlPage(context);
        }
        else if (path == "/stream")
        {
            ServeVideoStream(context);
        }
        else
        {
            context.Response.StatusCode = 404;
            context.Response.Close();
        }
    }

    void ServeHtmlPage(HttpListenerContext context)
    {
        string html = GetHtmlPage();
        byte[] buffer = System.Text.Encoding.UTF8.GetBytes(html);
        context.Response.ContentType = "text/html";
        context.Response.OutputStream.Write(buffer, 0, buffer.Length);
        context.Response.Close();
    }

    void ServeVideoStream(HttpListenerContext context)
    {
        context.Response.ContentType = "multipart/x-mixed-replace; boundary=frame";

        while (isRunning && context.Response.OutputStream.CanWrite)
        {
            if (currentFrameData != null && currentFrameData.Length > 0)
            {
                string boundary = "--frame\r\n";
                string header = "Content-Type: image/jpeg\r\nContent-Length: " + currentFrameData.Length + "\r\n\r\n";

                byte[] boundaryBytes = System.Text.Encoding.ASCII.GetBytes(boundary);
                byte[] headerBytes = System.Text.Encoding.ASCII.GetBytes(header);

                context.Response.OutputStream.Write(boundaryBytes, 0, boundaryBytes.Length);
                context.Response.OutputStream.Write(headerBytes, 0, headerBytes.Length);
                context.Response.OutputStream.Write(currentFrameData, 0, currentFrameData.Length);
                context.Response.OutputStream.WriteByte((byte)'\r');
                context.Response.OutputStream.WriteByte((byte)'\n');

                context.Response.OutputStream.Flush();
            }
            Thread.Sleep(33); // 约30fps
        }
    }

    System.Collections.IEnumerator CaptureAndBroadcast()
    {
        RenderTexture rt = new RenderTexture(captureWidth, captureHeight, 24);

        while (isRunning)
        {
            yield return new WaitForEndOfFrame();

            // 捕获相机画面
            if (captureCamera != null)
            {
                RenderTexture.active = rt;
                captureCamera.targetTexture = rt;
                captureCamera.Render();

                screenTexture.ReadPixels(new Rect(0, 0, captureWidth, captureHeight), 0, 0);
                screenTexture.Apply();

                captureCamera.targetTexture = null;
                RenderTexture.active = null;

                // 转换为JPEG
                currentFrameData = screenTexture.EncodeToJPG(70);
            }
        }
    }

    string GetHtmlPage()
    {
        return @"
        <!DOCTYPE html>
        <html>
        <head>
            <meta charset='utf-8'>
            <title>VR设备投屏</title>
            <style>
                img { width: 100%; max-width: 1920px; display: block; margin: 0 auto; border-radius: 8px; }
                .info { text-align: center; color: #fff; margin-top: 20px; }
            </style>
        </head>
        <body>
            <img src='/stream' id='screen' />
            <div class='info'>VR设备实时画面</div>
        </body>
        </html>";
    }

    string GetLocalIPAddress()
    {
        foreach (var ip in Dns.GetHostEntry(Dns.GetHostName()).AddressList)
        {
            if (ip.AddressFamily == AddressFamily.InterNetwork)
                return ip.ToString();
        }
        return "127.0.0.1";
    }

    void OnDestroy()
    {
        isRunning = false;
        httpListener?.Stop();
        httpThread?.Abort();
    }
}