# How card creation has been tested

Card creation is the M1 Proof of Concept: Plannr takes a shared link or a
screenshot and turns it into a card's details (title, start and end, place,
address, price, description and category), with a **flag** on anything it
isn't sure of. It has been tested in three ways:

1. **Automatic tests on made-up test pages**, run on every push to GitHub.
2. **An automatic test with a real hidden browser**, for pages that need JavaScript.
3. **Live checks by hand** with the testing tool, on real web pages and a screenshot.

The words "hidden event data" below mean **JSON-LD**: event details that
many websites put inside their pages for search engines (name, date, venue,
price) in a standard, machine-readable form. A person visiting the page never
sees it, but it's the most reliable thing Plannr can read.

## 1. The made-up test pages

There are 8 test pages in
[`backend/tests/Plannr.Tests/Fixtures/Pages/`](../../backend/tests/Plannr.Tests/Fixtures/Pages/).
They aren't real links. Each copies the **structure** of a real kind of site
(its hidden event data and its quirks) with invented content, because this
repository is public and a real page's text and images belong to its site
(decision D27).

In these tests, the internet and the AI are replaced by stand-ins: one hands
Plannr the test page as if it had been downloaded, and the other returns a
prepared answer and records whether Plannr asked it anything. So the 18
tests run offline in about a second and give the same result every time.
They're in `FixtureReadingTests.cs` (reading each page) and
`FixturePipelineTests.cs` (the whole card-creation process on each page).

Each screenshot below is what a person sees; the extract under it is the
hidden data Plannr actually reads (shortened).

### Ticket site, modelled on Eventbrite

![The ticket site test page](images/pages/ticketing-aggregate-offer.png)

```json
{ "@type": "BusinessEvent", "name": "Southbank Zine Fair",
  "startDate": "2027-02-13T11:00:00+00:00", "endDate": "2027-02-13T17:00:00+00:00",
  "location": { "name": "Riverside Hall", "address": { "streetAddress": "12 Example Walk, London, SE1 9ZZ" } },
  "offers": [ { "@type": "AggregateOffer", "lowPrice": "0.0", "highPrice": "8.5", "priceCurrency": "GBP" } ] }
```

- **What it tests:** the real Eventbrite page has four hidden blocks (page details, the event, an FAQ, breadcrumbs), and Plannr must keep only the event. Prices are written as text, and the low price is "0.0". The page's text must leave out the menu, footer and scripts.
- **Result:** a complete card from the hidden data alone. *Southbank Zine Fair*, Sat 13 Feb 2027, 11:00–17:00, Riverside Hall, £0–£8.50. The AI isn't asked, and nothing is flagged.

### Music venue

![The music venue test page](images/pages/music-venue-graph.png)

```json
{ "@graph": [
    { "@type": "Organization", "name": "Example Venue" },
    { "@type": "WebSite", "url": "https://venue.example/" },
    { "@type": ["MusicEvent", "Event"], "name": "The Night Owls + support",
      "startDate": "2026-11-27T19:30",
      "location": { "name": "Example Venue", "address": { "streetAddress": "1 Sound Street", "addressLocality": "Manchester", "postalCode": "M1 1AA" } },
      "offers": { "price": 18, "priceCurrency": "GBP" } } ] }
```

- **What it tests:** the event is nested in a list (`@graph`) with other things, its type is a list rather than one word, and the start time has no time zone.
- **Result:** *The Night Owls + support*, Fri 27 Nov 2026, 19:30 (read as UK time), 1 Sound Street, Manchester, £18. No AI, no flags.

### Community centre using WordPress's events calendar

![The WordPress test page](images/pages/wordpress-events-calendar.png)

```json
{ "@type": "Event", "name": "Winter Craft Market &#8211; Maker&#8217;s Edition",
  "description": "&lt;p&gt;Handmade gifts from forty local makers.&lt;\/p&gt; ...",
  "startDate": "2026-12-05T10:00:00+00:00", "endDate": "2026-12-06",
  "offers": { "price": "0", "priceCurrency": "GBP" } }
```

- **What it tests:** coded characters (`&#8211;` is a dash), web-page tags inside the description, and an end date with no time.
- **Result:** *Winter Craft Market – Maker's Edition*, with the description cleaned to plain text ("Handmade gifts from forty local makers. Hot drinks & mince pies."). It runs from Sat 5 Dec at 10:00 to Sun 6 Dec, with the end kept as a day because no time was given. It's free, at 4 Mill Lane, Leeds. No AI, no flags.

### A venue's "what's on" page

![The what's on test page](images/pages/venue-whats-on-list.png)

```json
[ { "@type": "TheaterEvent",   "name": "Autumn Revue",       "startDate": "2026-09-12T19:30:00+01:00" },
  { "@type": "ComedyEvent",    "name": "Late Laughs",        "startDate": "2026-11-14T20:00:00+00:00" },
  { "@type": "ScreeningEvent", "name": "Classic Film Night", "startDate": "2026-12-03T19:00:00+00:00" } ]
```

- **What it tests:** one page listing several events, one of them already over.
- **Result:** Plannr picks the first event that hasn't happened yet, *Late Laughs*. The tests use 21 Oct 2026 as "today", so the September show is in the past. Offering a choice on list pages is an open idea (decision D26).

### Restaurant

![The restaurant test page](images/pages/restaurant-local-business.png)

```json
{ "@type": "Restaurant", "name": "Example Noodle Bar", "priceRange": "££",
  "address": { "streetAddress": "22 Harbour Road", "addressLocality": "Bristol", "postalCode": "BS1 5AA" },
  "openingHoursSpecification": [ { "opens": "12:00", "closes": "22:00" } ] }
```

- **What it tests:** hidden data that describes a place, not an event.
- **Result:** the place and address come from the hidden data, and the AI supplies the title and the price ("from £11"). A restaurant has no date, so the start is **flagged as missing** for you to fill in.

### Blog post with no hidden data

![The blog test page](images/pages/blog-no-structured-data.png)

There's no hidden event data, only the article's text and its preview tags
(the title, description and image a link preview shows).

- **What it tests:** a page where the AI has to read everything.
- **Result:** the AI is asked once, with the article's text, and supplies the title, date, place and price (*Candlelit ghost walk*, York Minster steps, £12). With no description from the AI, the card uses the page's preview text. On a "10 things to do" article, that describes the whole article rather than the one activity, which is a known limit (decision D26).

### Page that only works with JavaScript

![The JavaScript-only test page, with JavaScript off](images/pages/javascript-shell.png)

The page is empty until its script runs, and here the script is deliberately
missing. The screenshot is taken with JavaScript turned off, which is how
Plannr's quick download sees it.

- **What it tests:** what happens to a page like this when it's read **without** a browser.
- **Result:** there's too little text to use. The card has only the page's title ("Example Events"), with the title, date, place and price all flagged for you to fill in. In the real program, this is when Plannr switches to the hidden browser (section 2).

### Page with broken hidden data

![The broken hidden data test page](images/pages/broken-json-ld.png)

```text
{ "@type": "Event", "name": "Pottery Taster Evening", "startDate": "2026-11-20T18:30", }, }    <- broken
{ "@type": "EducationEvent", "name": "Pottery Taster Evening", "startDate": "2026-11-20T18:30",
  "location": { "name": "Clay Studio" }, "offers": { "price": "35", "priceCurrency": "GBP" }, }
```

- **What it tests:** a hand-edited page with one broken block next to a usable one.
- **Result:** the broken block is skipped and the other is read: *Pottery Taster Evening*, Fri 20 Nov 2026, 18:30, Clay Studio, £35. No AI, no flags.

## 2. The real-browser test

Some sites build their page with JavaScript after it loads, like the test
page above. For those, Plannr opens the link in a hidden Chromium browser.
The test (`PlaywrightPageFetcherTests.cs`) starts a small web server on the
machine running the tests. It serves a page whose content ("Thrift Market,
Sat 14 Dec") only appears once its script has run, and the 5 tests check
that:

- the hidden browser runs the script and reads the content;
- it never downloads images, which saves time and data;
- a missing page gives a clear "content unavailable" message;
- the safety guard refuses a link to a local address (the real guard refuses the test's own local server).

These need Chromium installed, so GitHub runs them as a separate step, after
the quick tests pass.

## 3. Live checks with the testing tool

The testing tool, `Plannr.Eval`, runs the same card creation as the app
will, on a real link or a screenshot, and prints the card. It uses the real
internet and the real AI (Groq).

```bash
dotnet run --project backend/src/Plannr.Eval -- extract https://www.eventbrite.co.uk/e/big-finish-day-tickets-1988169832489
```

```bash
dotnet run --project backend/src/Plannr.Eval -- extract --image docs/testing/images/flyer.png
```

| What | When | Result |
|---|---|---|
| **An Eventbrite event**<br>[Big Finish Day](https://www.eventbrite.co.uk/e/big-finish-day-tickets-1988169832489) | 21 Oct, and again 10 Nov 2026 | Read entirely from the page's hidden event data in about 1.3 seconds, without the AI: *Big Finish Day*, Sat 17 Apr 2027, 10:00–18:30, Polish Social and Cultural Association POSK, 238-246 King Street, London W6 0RF, £0–£79. With the AI forced on (21 Oct), the hidden data won every field and the AI only added a category. Whether that £0 is a real free ticket or Eventbrite's default is open (decision D28). |
| **A Wikipedia article**<br>[Notting Hill Carnival](https://en.wikipedia.org/wiki/Notting_Hill_Carnival) | 21–22 Oct 2026 | No hidden event data, so the AI read the article. It gave the next carnival as the August bank holiday weekend, Sat 28 to Mon 30 Aug 2027, with no times, and flagged the price as missing (the article doesn't give one). |
| **A screenshot of a flyer**<br>[`images/flyer.png`](images/flyer.png), drawn for this test | 10 Nov 2026 | The AI read every field in about 1.8 seconds (below). |

![The flyer for a made-up event](images/flyer.png)

The flyer advertises a made-up event; its source is [`flyer.html`](flyer.html).
The tool printed this card (shortened):

```json
{
  "sourceType": "Image",
  "usedLlm": true,
  "title": "Lantern Night Market",
  "description": "A night market featuring street food, local makers, and live music.",
  "startsAt": "2027-01-22T17:00:00+00:00",
  "endsAt": "2027-01-22T22:00:00+00:00",
  "locationName": "Old Wharf Yard",
  "address": "14 Canal Street, Coventry",
  "priceMinPence": 400,
  "priceMaxPence": 400,
  "currency": "GBP",
  "category": "markets",
  "flags": []
}
```

Every field is right except one judgement: the flyer says "Entry £4 ·
Under-12s free", and the card says £4 rather than £0–£4. How a concession
like that should count is one of the open data pool rules (decision D44).

The first screenshot check, on 22 Oct, used a similar drawn flyer, which the
same AI model also read correctly. That image was kept in a temporary folder
that has since been emptied, so this flyer replaces it.

## What hasn't been tested yet

- **A real website that only works with JavaScript.** So far, only the local test page.
- **TikTok links.** They come in M6.
- **Screenshots shared from the phone.** They come in M6; so far only through the testing tool.
- **Accuracy over many real links.** That's what the data pool (M2) measures.

## Running the tests yourself

All the automatic tests (the browser tests need Chromium installed):

```bash
dotnet test backend
```

Everything except the browser tests:

```bash
dotnet test backend --filter "Category!=Integration"
```

Just the test pages:

```bash
dotnet test backend/tests/Plannr.Tests --filter "FullyQualifiedName~Fixtures"
```

Retake the screenshots on this page (needs Edge or Chrome):

```bash
python docs/testing/capture.py
```
