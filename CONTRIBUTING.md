# Contributing

Bugs, ideas and questions are welcome as [issues](https://github.com/lokidata/kiln-chest-sorter/issues/new/choose), in English or French. Report a
security problem in private, see [SECURITY.md](SECURITY.md).
Everyone here follows the [code of conduct](CODE_OF_CONDUCT.md).

For a pull request:

- Open an issue first for more than a small fix, so that we agree on what it should do.
- The README says under [Building](README.md#building) what you need and how to run the tests. They need no game.
- Write the test first: see it fail, then make it pass.
- Run `kiln test` on a test server only, never where people play: it spawns and destroys chests.
- Texts players see are in `src/KilnChestSorter/Texts`, one file per language. A new text goes in all of them.
- The mod is under the MIT licence, and so is what you add.

`main` takes pull requests only, and CI has to pass.
