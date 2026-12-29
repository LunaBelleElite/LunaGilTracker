# Luna Gil Tracker

**See when something you want is cheap, and where your gil went.**

Luna Gil Tracker is a Dalamud plugin for Final Fantasy XIV. It checks prices for
items on your watch list, and it keeps a record of the gil you make and spend, per
character. It never buys or sells anything for you.

## Add the repository in the game

One Dalamud repository carries all of LunaBelleElite's plugins, so you only add it
once.

1. Type `/xlsettings` and open the **Experimental** tab.
2. Under **Custom Plugin Repositories**, paste this address:
   `https://raw.githubusercontent.com/LunaBelleElite/LunaPlugins/main/repo.json`
3. Click the plus button, then **Save and Close**.
4. Open `/xlplugins`, search for **Luna Gil Tracker** and install it.

## Commands

- `/lgt` shows or hides the gil tracker.
- `/lgt prices` shows or hides the price watch list.
- `/lgt check` checks prices now.
- `/lgt ledger` shows or hides the ledger.
- `/lgt config` opens the settings.

## Watch prices

Add an item, give it a target price if you like, and press **Check prices**. It
flags anything at or below your target, or below its usual price once it has a few
days of history. A row that watches both NQ and HQ shows the cheaper one and says which.

Prices are only fetched when you ask. An item you just checked is skipped for 15
minutes, on every world, so pressing twice costs nothing. A failed try counts too.
If the service is busy, one check retries a few times before it gives up.
A check needing more than 25 requests asks you first. Past market sales are no longer
part of a check: after it, if **Fetch past sales** is on (you can turn it off), they download
slowly in the background, one item at a time, and a **Stop past sales** button halts it.
Pressing Check prices pauses that download and it carries on afterwards.

For an item that watches one world, the list shows the last sale and, with past
sales on, the sales per day. Right-click it and choose **Open history** to see a graph and table of what it
sold for across every world in your chosen reach (click a table heading to sort it); a **Fetch past sales** button there downloads that one item's sales straight away. **Show prices across
worlds...** compares an item across the worlds you can travel to (every check already searches them all; click a heading to sort), and looking
one up on the in-game market board saves its prices too.

## Hear about it when your price turns up

Set a target and press **Check prices**. If something is at or below it, you get a
chat line naming the item, the price and the world, a banner on screen and a sound.
You hear it once, then again only if the price drops further, you change the target,
it goes back up and returns, or you reload the plugin. Each of the three can be
switched off in the settings, where **Test alert** shows you what they look like.
Nothing watches in the background, so an alert only follows a check you start.

## Track your gil

This part runs by itself. You get a graph of your total gil (retainers included),
your totals and a ledger covering market purchases, shop trades, crafts and
retainer sales, including what your crafted items earned after materials. You can
fix or add entries and export to CSV.

The game doesn't always say why your gil changed, so some entries are marked as
probable, and gil it can't explain shows up as an untracked change. Retainers are
read when you open them, and if one you've opened before holds gil that nothing
recorded here explains (you played on another computer, say), it counts as a sale
with no item. If you dismiss one, right-click it on the Retainers tab
and choose Forget, so its gil stops counting. Earlier points on the gil graph can
drop too.

If you play the same character on two computers, the **Sync with another computer**
button on the ledger window saves one file on the first and imports it on the second,
then the other way round, so both ledgers match. It shows what it would change and
makes a safety copy first, takes off retainer gil both computers counted, and keeps
your own edits and deletes. Update the plugin on every computer before you sync. It
doesn't sync retainers' records, settings or the watch list. A sale message doesn't
say which retainer sold, so now and then an item can show as sold twice, or some gil
can be counted twice; you can edit or delete the extra entry.

Every table sorts when you click a column heading: a second click reverses it and a third goes back to the usual order.
The price watch list and the ledger's Entries tab remember their sort.
In the ledger you pick which columns show. Point at a sale of several items, or
at text that's cut off, to read all of it.

## Colour it your way

There are six colour themes, and you can change any colour. In `/lgt config`,
on the **Appearance** tab, save your own by name and load it again after a settings
reset. The same tab has a **Colour vision** choice (Standard, Red-green or
Blue-yellow) that picks gain and loss colours that are easier to tell apart; all my
plugins share it. Saved themes sit in one folder that my plugins using the same theme code
share, so deleting one there deletes it for all of them.

## What it won't do

It can't see your own gil from before you installed it, so your past retainer sales
aren't imported. It only supports the global client.

## Your data

Your history and ledger are files in the plugin's config folder, next to a small
note of what you checked in the last few minutes, so a restart doesn't ask again.
Saved themes are the exception: they're in `pluginConfigs\LunaThemes`.

Data provided by Universalis.
Price requests go to [universalis.app](https://universalis.app). They carry item
ids and world or data center names, how far back to look, and the plugin's name and
version. Your character's name is never sent. Other plugins on your computer can
read your watch list and stored prices, and can add items to your watch list.

Players upload that data, so a listing can be gone by the time you get there.

## What you need

- Final Fantasy XIV with Dalamud (API level 15).
- An internet connection for price checks.

## Something not working right?

[Open an issue](https://github.com/LunaBelleElite/LunaGilTracker/issues). In
`/lgt config`, under **Diagnostic report**, **Create diagnostic report** writes a text file to attach. Read it
first: it hides the names the plugin knows, but it can miss others. Nothing is sent
for you.

You can also find me on the
[LunaPrograms Discord](https://discord.gg/64Gg9qdgsT), in the FF14 Plugins section.

## Licence and credits

Luna Gil Tracker is free software under the GNU Affero General Public License
version 3, which you'll find in the `LICENSE` file. Copyright 2026
LunaBelleElite. It isn't affiliated with or endorsed by Square Enix. Final Fantasy
is a trademark of Square Enix.

The theme code and settings gear come from my own
[LunaPluginsLibrary](https://github.com/LunaBelleElite/LunaPluginsLibrary), also
AGPL-3.0.
