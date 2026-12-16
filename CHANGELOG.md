# Changelog

## 1.10.0.3 - 2026-12-15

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
