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
days of history.

Prices are only fetched when you ask. Items checked in the last hour are skipped
unless you tick **Force**, and a check needing more than 25 requests asks you first.
A check also fetches past market sales, which you can turn off. You can compare an
item across the worlds you can travel to. Looking up an item on the in-game market
board saves its prices too.

## Track your gil

This part runs by itself. You get a graph of your total gil (retainers included),
your totals and a ledger covering market purchases, shop trades, crafts and
retainer sales, including what your crafted items earned after materials. You can
fix or add entries and export to CSV.

The game doesn't always say why your gil changed, so some entries are marked as
probable and some are left for you to look at. Retainers are read when you open
them.

## What it won't do

It can't see anything from before you installed it, so your past retainer sales
aren't imported. It only supports the global client.

## Your data

Your history and ledger are files in the plugin's config folder.

Data provided by Universalis.
Price requests go to [universalis.app](https://universalis.app). They carry item
ids and world or data center names, how far back to look, and the plugin's name and
version. Your character's name is never sent. Other plugins on your computer can
read your watch list and stored prices.

Players upload that data, so a listing can be gone by the time you get there.

## What you need

- Final Fantasy XIV with Dalamud (API level 15).
- An internet connection for price checks.

## Something not working right?

[Open an issue](https://github.com/LunaBelleElite/LunaGilTracker/issues). In
`/lgt config`, **Create diagnostic report** writes a text file to attach. Read it
first: it hides the names the plugin knows, but it can miss others. Nothing is sent
for you.

You can also find me on the
[LunaPrograms Discord](https://discord.gg/64Gg9qdgsT), in the FF14 Plugins section.

## Licence and credits

Luna Gil Tracker is free software under the GNU Affero General Public License
version 3, which you'll find in the `LICENSE` file. Copyright 2026
LunaBelleElite. It isn't affiliated with or endorsed by Square Enix. Final Fantasy
is a trademark of Square Enix.
