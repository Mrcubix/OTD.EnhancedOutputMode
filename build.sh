#!/usr/bin/env bash

dotnet restore

dotnet publish OTD.EnhancedOutputMode -c Release -o temp $@ || exit 1

# create a folder if it doesn't existr named "build"
if [ ! -d "build" ]; then
    mkdir build
else
    rm -rf build/*
fi

mv temp/OTD.EnhancedOutputMode.dll build/OTD.EnhancedOutputMode.dll
mv temp/OTD.EnhancedOutputMode.pdb build/OTD.EnhancedOutputMode.pdb
mv temp/OTD.EnhancedOutputMode.Lib.dll build/OTD.EnhancedOutputMode.Lib.dll
mv temp/OTD.EnhancedOutputMode.Lib.pdb build/OTD.EnhancedOutputMode.Lib.pdb
mv temp/OTD.EnhancedOutputMode.Native.dll build/OTD.EnhancedOutputMode.Native.dll
mv temp/OTD.EnhancedOutputMode.Native.pdb build/OTD.EnhancedOutputMode.Native.pdb
mv temp/VMulti.dll build/VMulti.dll
mv temp/VMulti.pdb build/VMulti.pdb
mv temp/VoiD.dll build/VoiD.dll
mv temp/VoiD.pdb build/VoiD.pdb

(
    cd ./build

    zip -r OTD.EnhancedOutputMode-0.6.x.zip ./*

    # Compute checksums
    sha256sum OTD.EnhancedOutputMode-0.6.x.zip > hashes.txt
)