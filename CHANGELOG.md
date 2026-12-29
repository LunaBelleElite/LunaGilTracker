# Changelog

## 1.14.0.0 - 2026-12-28

- **Before you sync:** update the plugin on every computer. Once 1.14 has written to your ledger, an older version of the plugin can no longer use it: it turns the ledger read-only, stops recording, and does not show the months 1.14 wrote. It also cannot import a 1.14 sync file. Updating brings everything back.
- Changed: gil a retainer you have opened before has gained, and that nothing explains (for example from playing on another computer), is now counted as a sale with no item, marked "from play this computer did not see". If you handed it that gil on your other computer and the amounts match, it is recorded as a transfer.
- Changed: syncing the other computer's file later corrects those entries, including retainer gil both computers counted. Entries you edited, deleted or restored yourself stay as you left them.
- Fixed: a trade that both gave and received gil is now recorded as both sides, not as an untracked change.
- Fixed: several items sold at once are split into one sale each when the gil matches their listed prices. Unit prices are then before tax, like other sales.
- Fixed: two cases where one sale was counted twice (a stack that sold and was listed again smaller, and a sale the game announced on only one of two synced computers), and a deleted sale coming back after a sync.
- Note: entries already in your ledger are left as they are.
- Note: a sale message does not say which retainer sold, so one retainer's rise can use up another's message and show an item as sold twice (your gil total stays right). Gil you handed a retainer on your other computer, with no matching amount to find, counts as a sale. A sale you delete before opening that retainer again can come back, and a sync can still leave some gil counted twice or, rarely, too little.

## 1.13.0.0 - 2026-12-16

- New: every table in the plugin now sorts when you click a column heading, and every heading has a tip. This covers the front page's recent entries, the price watch list, the Prices Across Worlds tables, the history window, the entry editor's history, and every Ledger tab. The first click sorts (dates, gil amounts and counts start with the biggest or latest), a second click reverses it, and a third goes back to the table's usual order. The Prices Across Worlds table always keeps a sort, so it has no third click.
- The "All worlds" and "Total" rows stay at the bottom and do not sort, and button columns do not sort.
- On the Rewards tab the group subtotals stay: rewards sort inside each group, and sorting by Group moves whole groups with their subtotals.
- Sorting is not remembered, except on the watch list and the Ledger Entries tab, which keep theirs. Your old settings still load.
- Changed: worlds that tie in the Prices Across Worlds table now stay in the order they came, with your home world first.
- Note: the widths and sort the game remembered for the old tables may be forgotten once.
- The watch list and the Entries tab put your saved sort back on their first draw if the game's own remembered sort differed.
- Headings on the Prices Across Worlds day table and the entry editor's history, and most watch list headings, now say "Click to sort."; a few long tips were shortened.

## 1.12.1.0 - 2026-12-16

- New: in an item's history window you can click a column heading (Date, Quality, Low, Median, High, Sales or Units) to sort the table by it. The first click puts the biggest or latest first and shows a small arrow on the heading; a second click reverses it; a third goes back to the usual order (newest day first, normal quality before high quality). Days that tie keep the usual order. The sort is not remembered, and the graphs never change. Pointing at a heading tells you this.

## 1.12.0.0 - 2026-12-16

- Changed: an item's history window now shows past sales from every world in your chosen reach (**My region** or **All data centers**), not just one. Each day shows the lowest low, the highest high and a middle price weighted by how many sales each world had; sales and units are added up. A line under the item name says how many worlds that is and how many have sales stored. A world with nothing stored adds nothing until you press **Fetch past sales** or the background download reaches it.
- Changed: an item on a world outside your own region still shows its own world's days, counted in that line.
- New: a **Show** choice on the graphs: Lowest (the default), Median or Highest. The graph title follows it, and it goes back to Lowest each time the window is opened.
- Removed: the **Listing prices** tab, the tabs and the "days shown" box in the history window. The watch list already shows the lowest current price across your reach and the Typical price. Past sales are always the last 30 days, plus today.
- Fixed: the history window no longer holds up the game while it reads the stored past sales of many worlds. For a moment after you open it, it says "Reading the stored past sales.", and it reads again when you press **Fetch past sales** or about once a minute.
- Fixed: if one world's stored file cannot be read, the other worlds' days still show. If it is your item's own world, a grey note above the rows says so.
- Note: the lowest low of a day can come from a single sale on a world with few sales, and the world count in the line can include worlds the market data service does not list.

## 1.11.0.0 - 2026-12-15

- Changed: the price watch list now searches your whole chosen region on every check, not just your home world. **Current lowest** shows the cheapest price anywhere in it, with the world it is on, for example `1,399 (Leviathan)`. "Is it on sale", your target price, Typical and price alerts all use that price, and an alert names the world.
- Changed: the two choices under the Add box decide how far a check looks. **My region** searches every world in your home region. **All data centers** also searches the other regions your Data Center Travel can reach. A short line under them says so.
- Changed: because every check now looks at every world in that choice, it sends more requests than before (one listings request per data center for every 100 items). The "Send N requests" question shows the real number, and a check never sends more than that. The 15-minute wait for each item and the request limit are the same.
- Changed: past sales no longer download during a check, so a check is quicker. After it, if **Fetch past sales** is on, they trickle in slowly in the background, one item at a time, with a pause between requests. A line under the check area shows how far along it is and has a **Stop past sales** button; pressing Check prices pauses the download and it starts again afterwards. At most 30 days are downloaded for each world.
- Added: a **Fetch past sales** button in the history window downloads one item's past sales straight away, even if the setting is off.
- Changed: **Show across worlds...** is now **Show prices across worlds...** and the window is called **Prices Across Worlds**. It fills in after any check, with no setting to turn on first, and you can click a column heading to sort the worlds (click again to reverse). Sales per day now counts only the days that were actually downloaded.
- Changed: the data age shown for a price, and the "is it old" check, now use the world that actually has the cheap listing. A price alert for a "My region" item can come again even when a check could not get every listing.
- Changed: clearer wording on the Check prices button, its prompts and the Cancel messages, and the first choice under Add now reads **My region**.
- Removed: the world box next to Add (an item is now always added on your home world and priced across your whole choice), the **Compare prices using** setting, the **Default world** setting, the **Track prices across worlds** checkbox, and the **Across worlds** choice in a row's right-click menu. Your old settings and watch list load as before; the removed choices are simply ignored.
- Other programs asking for an item's latest price through the plugin still get the home world's own price, as before.
- Fixed: pressing Check prices while past sales are downloading now stops them straight away, even right after pressing a history window's Fetch past sales. If you answer the "Send N requests" question with Cancel, the paused download carries on by itself.
- Fixed: the history window's Fetch past sales keeps working from the data-center list the plugin already has when the market data service refuses a fresh one. The empty Past sales tab now tells you to press Fetch past sales, and the setting's tip no longer says the button always works (it is greyed out until your home world is known and while a check runs).
- Fixed: a damaged "last fetched" time far in the future can no longer keep an item from ever downloading again.
- Fixed: if the saved list of data centers is old and refreshing it fails, a check now still searches every data center in your reach using the saved list, instead of skipping the other data centers.

- Fixed: the text on the selected tab is now readable in the settings window, the ledger window and the history window, whatever theme you use. It can take one frame to catch up right after you click a tab.
- Changed: in Settings, the Appearance tab now sits before Diagnostic report.

## 1.10.0.2 - 2026-12-15

- New: the sync window has an **Open folder** button, under the line shown after you save a sync file and next to Refresh. It opens the folder the sync files live in, and creates it first if you have never saved one on this computer, so you know where to drop the file.
- Fixed: on the price watch list, the whole row now lights up when you hover it, and right-clicking anywhere on the row opens its menu. Before, only the item name did.

## 1.10.0.1 - 2026-12-15

- New: sync your ledger between two computers. (1.10.0.0 was never released, so this is the first version with it.) If you play the same character on two PCs, each one has only the gil it saw. The ledger window has a **Sync with another computer** button: save a sync file on one computer, copy it to the other, and import it there. Do it both ways and both ledgers end up the same. Export a fresh file just before importing, and import only the newest one.
- Before anything changes, the import shows what it would add, skip and fix, asks for a reason, and keeps a safety copy of the ledger months and gil readings it touches. Importing the same file twice changes nothing.
- An "untracked change" that was only the gil you earned on your other computer is removed or made smaller, and you can restore it.
- Not synced: retainers' records, settings, the watch list and price history. Playing the same character on both computers at the same time isn't supported.
- Both computers need this version or newer. A sync file from a newer version is refused with a note to update first, and sync files from older formats still import.

## 1.10.0.0 - 2026-12-15

- New: sync your ledger between two computers. If you play the same character on two PCs, each one has only the gil it saw. The ledger window has a **Sync with another computer** button: save a sync file on one computer, copy it to the other, and import it there. Do it both ways and both ledgers end up the same. Export a fresh file just before importing, and import only the newest one.
- Before anything changes, the import shows what it would add, skip and fix, asks for a reason, and keeps a safety copy of the ledger months and gil readings it touches. Importing the same file twice changes nothing.
- An "untracked change" that was only the gil you earned on your other computer is removed or made smaller, and you can restore it.
- Not synced: retainers' records, settings, the watch list and price history. Playing the same character on both computers at the same time isn't supported.

## 1.9.0.2 - 2026-12-15

- Updated the shared library my plugins use; nothing you will notice changes.

## 1.9.0.1 - 2026-12-15

- Fixed: if the saved window size in the settings file was edited by hand into something that isn't a size, the settings used to fail to load. The window now just opens at its default size.
- Nothing else changes.

## 1.9.0.0 - 2026-12-15

- Settings now has tabs: General, Diagnostic report and Appearance. The tab bar stays put while you scroll, and the sections on General (Price checks, Price alerts, Price history, Ledger, Gil message rows) start closed as before.
- New: a Colour vision choice on the Appearance tab (Standard, Red-green or Blue-yellow) picks gain and loss colours that are easier to tell apart. My other plugins share the choice.
- Fixed: pointing at a colour square no longer shows two popups.
- The entry editor reads "Type: ..." and "Local Time: ..." without the "cannot be changed" notes, and its time box is labelled "Local Time".
- Window titles now start each word with a capital, such as "Price Watch List" and "Across Worlds". Your window positions are kept.
- Removed: the Advanced setting "Most sales one history request asks for". It was rarely worth changing; the plugin now always asks for 10000. A value you saved is ignored.

## 1.8.0.0 - 2026-12-14

- Before you update: going back is not seamless. Once this version has saved your settings, 1.7.0.0 and older can't read them and will start with the defaults. A copy of your old settings file, `LunaGilTracker.json.before-shared-themes`, is made first, so you can put it back. Your ledger, price history and watch list aren't affected.
- Saved themes now live in one folder, `LunaThemes`, shared by my plugins that use the same theme code. The ones you saved before are copied in, and the old folder is left as it was. Deleting a theme now deletes it for all of those plugins, which is why the button asks "Confirm delete (all plugins)".
- Your chosen theme and your own colours carry over, and the six themes look the same.
- A few theme tooltips and messages are worded differently, and "Reset to preset" sits on its own row.
- Known issue: pointing at a colour square shows two popups at once. It will be fixed in a later version.

## 1.7.0.0 - 2026-12-14

- New: the price watch list, Gil Tracker and ledger windows have a gear on their title bar. Click it to open Settings. This one came from user feedback, and the Settings buttons you already know are still there.
- Open ledger, Check prices and Settings at the bottom of the Gil Tracker window now have a coloured tint and outline, so they're easier to spot.
- Settings is tidier: it opens as a list of sections, all closed. Click the one you want, or hover it to see what's inside.
- When a change needs a reason, the empty box is now outlined, with a line under it telling you to type one.
- Naming an "Unexplained" entry is quicker: pick its label and save. Leave the reason empty and the history notes which label you picked.
- The gil graph's Balance view has less clutter. The one-item colour key is gone, and if your retainers are included so is the "Total gil (with retainers)" heading, since "Total wealth" just above already says that. The graph moves up into the space.

## 1.6.0.1 - 2026-12-14

- Fixed: after saving a new theme under "My themes", the list could jump to the first theme, so Load or Delete hit the wrong one. It now stays on the one you saved.
- Fixed: "Confirm delete" could stay waiting after you saved or closed the window, so a single click later deleted the theme. It now asks for both clicks again.

## 1.6.0.0 - 2026-12-14

- New: point at a sale or purchase of several items, in Recent entries or the ledger's Entries tab, to see every item, one per line. Very long lists split into two columns.
- Many tooltips are reworded in plainer language, and some that were wrong are corrected.
- More things explain themselves when you point at them: the ~ marks, "at least" and "at most" figures, text that's cut off or greyed, and the across-worlds trend.
- You can now hide the "#" column on the ledger's Entries tab, like any other column. At least one column always stays on screen.
- The "Columns" button now says "Show columns" and how many are showing. It gets an outline when some are hidden.
- The "Audit: ... intervals balanced" line is gone from the ledger window. The check itself still runs for the diagnostic report.
- Fixed: on light themes such as Parchment and Burgundy leather, table headings, tabs and the title bar are readable now.
- New: "My themes" in Settings, under Appearance. Save your colours by name, then load or delete them later. They're small text files in a themes folder, so resetting your settings keeps them.
- New: on the ledger window, point at text that's cut off to read all of it.
- Fixed: the gil graphs could look different depending on which range you'd viewed before. Each range now starts the same way every time.
- Fixed: the dates under the graphs are clearer for a week by the hour, and for months from two different years.
- The lines in every table are stronger, so it's easier to tell the columns apart.
- "General pot" on the Crafted profit tab is now "Other trading".
- On the gil graph, "Closing balance" is now "Gil at end".
- Fixed: some popups didn't wrap or showed two at once, and a few messages were missing capitals or full stops.

## 1.5.0.0 - 2026-12-13

- New: a "Hide ~ on totals" box on the ledger window, next to "Show deleted". Tick it to take the ~ off the By item and By day totals. Single entries keep theirs, and pointing at a total still tells you how many inferred entries it holds.
- The "needs a look" notice and its list are gone, along with the "Needs a look" status and the "entries need a look" count on the audit line.
- You can still edit, delete and restore any entry. You can no longer tag an untracked change as seen, or turn it into a labelled entry. If you want it counted, delete it and add a manual entry instead.
- Your stored entries and your gil figures haven't changed. The CSV notes column no longer lists NeedsReview.

## 1.4.0.0 - 2026-12-13

- Changed: Made vs spent and Crafted profit are now line graphs instead of bars. Each adds up across the range you pick, starting at zero on the left and filling to the right, like your balance.
- Made vs spent has a green Made line and a red Spent line, so the gap between them is what you netted. The totals are above the graph.
- Crafted profit is one line, green if you came out even or ahead over the range and red if you lost gil.
- Hover the graph to see that day's figures (or hour's, or week's) and the totals up to then.

## 1.3.0.0 - 2026-12-13

- New: Luna Profit Board can add items to your watch list from its right-click menu. They are watched on your home world, NQ and HQ, with no target price, and ones you already watch there are left alone.
- The menu entry needs Profit Board 1.1.0.0 or newer.
- New: in the ledger's Entries tab, click a column heading to sort. A third click puts the normal order back.
- New: a Columns button there lets you pick which columns you see. Your choice and your sort are remembered.
- Changed: the History, Edit and Delete buttons are gone from the Entries tab. Right-click an entry instead, and pick Edit transaction to change it.
- Changed: you can't change an entry's time any more. You still set it when you add one. For another time, delete the entry and add it again.
- Changed: "Kind" now reads "Type".
- Fixed: if the game is slow to report the gil for a market purchase or a shop sale or purchase, that gil should no longer be counted a second time. The entry is matched to it when it arrives, if the amounts add up exactly, it takes no more than two minutes, it's the same login and you haven't edited the entry. Entries already counted twice stay as they are.
- Changed: your gil is now also checked about once a second while you're logged in, so a change should be noticed within about a second.
- Fixed: the note box for the diagnostic report now wraps long lines and follows your cursor. Undo (Ctrl+Z) doesn't work in that box.
- The three changes above haven't been tried in the game yet.

## 1.2.1.0 - 2026-12-12

- New: right-click a retainer on the Retainers tab to forget one you no longer have. It asks first. Earlier points on the gil graph can drop when you do.
- Fixed: several mix-ups with retainers that could show a sale that never happened, miss a real one, or get a retainer's gil wrong.
- Fixed: the past part of the gil graph could be off after a retainer sale.
- Fixed: gil you got just before logging out is now recorded.
- Fixed: the long tables in the ledger now scroll, with the headings staying put.
- Fixed: price age and alerts for data center and region prices. Alerts name the world when it is known.
- Fixed: sold-out items, short sales histories and odd one-off prices no longer give misleading figures.
- The past sales graph draws a day far above or below the rest as a triangle, so the others stay readable.
- You get a warning if your minimum number of days can never be reached.
- Fixed hard-to-read text on some custom colours, and error messages in the log no longer include file paths.

## 1.2.0.0 - 2026-12-12

- New: price alerts. When a check finds something at or below your target, you get a chat line, a banner and a sound. You can switch each one off and try them with Test alert.
- Fixed: watching the same item twice on one world (say NQ and HQ) left one of them without a price flag. This was in 1.1.0.0 too.
- Fixed: the current price ignored whether you watched NQ or HQ. This was in 1.1.0.0 too.
- Fixed: an old price stayed on the list after that quality had sold out. This was in 1.1.0.0 too.
- Rows that watch both NQ and HQ now show the cheaper one and say which it is. An old price does not beat a fresh one.
- Other plugins that ask about your sale flags now get NQ and HQ each judged by its own watch entry, and no longer get sold-out prices.
- The plugin list now shows each /lgt command on its own line.
- The watch list now shows the last sale and, with past sales on, how many sales a day each item gets.
- Open history now has a Past sales tab with a graph and a table of what things actually sold for.
- You can check an item again after 15 minutes instead of an hour. I took out the Force box.
- A failed check now has the same wait, and reloading or restarting does not reset it.
- Fixed old sales being counted twice after you looked at the market board.
- Your watch list column widths and sort order go back to default once.

## 1.1.0.0 - 2026-12-12

- The gil graph now shows one line for your total gil, yours and your retainers' together. Earlier points are worked out from the ledger, so they can be off.
- Fixed graph labels that could read the same or sit on the line.
- A retainer the plugin knows by name now stays in your Total wealth, however long since you opened it. A dismissed one stays too.
- Fixed cases where moving gil to or from a retainer could throw off your total.

## 1.0.0.0 - 2026-12-12

- First public release.
- A price watch list with target prices, checked when you press the button.
- A gil tracker and ledger for what you make and spend, including crafts and retainer sales.
