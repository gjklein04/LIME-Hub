namespace LocalAIStarterPack.Services;

/// <summary>Remove edge-connected pixels matching the top-left background, preserving enclosed areas.</summary>
public static class FlatBackground
{
    public static void Clear(int[] pixels, int width, int height, int tolerance)
    {
        if (width <= 0 || height <= 0 || pixels.Length != checked(width*height))
            throw new ArgumentException("Invalid image dimensions.");
        int key = pixels[0];
        var queue = new Queue<int>();
        void Visit(int i)
        {
            int pixel = pixels[i];
            if (pixel == 0 || Math.Abs((pixel & 255)-(key & 255)) > tolerance ||
                Math.Abs(((pixel>>8)&255)-((key>>8)&255)) > tolerance ||
                Math.Abs(((pixel>>16)&255)-((key>>16)&255)) > tolerance) return;
            pixels[i] = 0;
            queue.Enqueue(i);
        }
        for (int x=0; x<width; x++) { Visit(x); Visit(pixels.Length-width+x); }
        for (int y=0; y<height; y++) { Visit(y*width); Visit(y*width+width-1); }
        while(queue.TryDequeue(out int i))
        {
            if (i%width != 0) Visit(i-1);
            if (i%width != width-1) Visit(i+1);
            if (i>=width) Visit(i-width);
            if (i<pixels.Length-width) Visit(i+width);
        }
    }
}
