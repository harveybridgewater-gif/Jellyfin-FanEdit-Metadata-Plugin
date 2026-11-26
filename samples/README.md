# Sample pages for the parser self-test

The self-test (`tests/ParserSelfTest`) checks the parsers against real pages. Those pages belong to
fanedit.org and moviesremastered.com, so they are not committed. To run the test, save these pages
into this folder with the names shown (Ctrl+S in a browser, "Webpage, HTML only"):

| File | Page |
|---|---|
| `ifdb-detail-predator2.html` | https://fanedit.org/predator-2-refined/ |
| `ifdb-search-alien.html` | https://fanedit.org/fanedit-search/search-results/?query=all&scope=title&keywords=Alien&order=rdate |
| `mrdb-detail-t2.html` | https://www.moviesremastered.com/movieinfo.php?id=10568 |
| `mrdb-hub.html` | https://www.moviesremastered.com/hub.php |
| `mrdb-search-terminator.raw.html` | https://www.moviesremastered.com/searchresults.php?searchtype=Title&searchterm=Terminator |
| `mrdb-detail-t2.raw.html` | the same as `mrdb-detail-t2.html`, fetched without a browser (optional) |

Then run:

```
dotnet run --project tests/ParserSelfTest -- samples
```

The expected values in the test match the pages as they were in November 2026; ratings, view counts
and result lists change over time.
