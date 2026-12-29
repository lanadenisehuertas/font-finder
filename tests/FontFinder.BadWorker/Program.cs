// A stand-in for FontFinder.Worker that crashes or stalls on request, spoken to over the same protocol. Tests only.
while (Console.ReadLine() is { } line)
{
    if (line.Contains("crash")) Environment.Exit(5);
    if (line.Contains("hang")) Thread.Sleep(Timeout.Infinite);
    Console.WriteLine("{\"Path\":" + line + ",\"Hash\":\"ok\"}");
}
