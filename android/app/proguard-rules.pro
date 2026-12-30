# No keep rule: the rules of the libraries and those made from the manifest cover what is found by name.

# Names stay as in the source. Android gives saved screens back by class name, so a name that changes from one
# version to the next could crash the app after an update. The source is public: nothing to hide either.
# The mapping file is still needed to read the line numbers of a crash.
-dontobfuscate
