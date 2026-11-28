using UglyToad.PdfPig;
using var pdf = PdfDocument.Open(@"C:\Users\Gaber\OneDrive\Desktop\Evaluating the Impact of a Game-Based Learning System.pdf");
Console.WriteLine("PAGES=" + pdf.NumberOfPages);
foreach (var page in pdf.GetPages()) { Console.WriteLine($"---PAGE {page.Number}---"); Console.WriteLine(page.Text); }
