ARCH?=$(shell uname -m | sed -e s/i.86/x86/ -e s/x86_64/x64/)
CONFIGURATION ?= ReleaseLinux
# Prefer the installed libraries. Runtime-only installations may lack pkg-config metadata.
ifndef FFMPEG_MAJOR
AVFORMAT_VERSION := $(shell pkg-config --modversion libavformat 2>/dev/null || ffmpeg -version 2>/dev/null | awk '$$1 == "libavformat" {print $$2}')
FFMPEG_MAJOR := $(if $(filter 63.%,$(AVFORMAT_VERSION)),9,8)
endif
DOTNET_ARGS = -p:Platform=$(ARCH) -c $(CONFIGURATION) -p:FFmpegMajor=$(FFMPEG_MAJOR)
# GStreamer playback needs the glue library. make builds it only if the GStreamer development files are installed.
GSTREAMER_PKGS = gstreamer-1.0 gstreamer-base-1.0 gstreamer-controller-1.0
all:
	$(MAKE) -C PitchTracker
	@if pkg-config --exists $(GSTREAMER_PKGS); then \
		$(MAKE) -C GstreamerSharpGlue; \
	else \
		echo "GStreamer development files not found. The glue library for GStreamer playback is not built."; \
	fi
	dotnet build Vocaluxe/Vocaluxe.csproj $(DOTNET_ARGS)
	for project in PartyModes/*/*.csproj; do dotnet build $$project -c $(CONFIGURATION) || exit 1; done

clean:
	dotnet clean Vocaluxe/Vocaluxe.csproj $(DOTNET_ARGS)
	$(MAKE) -C PitchTracker clean
	$(MAKE) -C GstreamerSharpGlue clean

.PHONY: all clean install install_icon run test
run:
	./vocaluxe

test: all
	dotnet test Tests/Tests.csproj $(DOTNET_ARGS)

INSTALLPATH?=/usr/share/vocaluxe
WRONG_ARCH=$(shell echo $(ARCH) | sed -e s/x86/x64/ -e s/x64/x86/)
install:
	mkdir -p $(DESTDIR)$(INSTALLPATH)
	cp -ru Output/. $(DESTDIR)$(INSTALLPATH)
	rm -rf $(DESTDIR)$(INSTALLPATH)/$(WRONG_ARCH)

ICONPATH?=/usr/share/applications
install_icon:
	mkdir -p $(DESTDIR)$(ICONPATH)
	cp Vocaluxe/Linux/Package/Vocaluxe.desktop $(DESTDIR)$(ICONPATH)/
	sed -i -e 's=INSTALLPATH=$(INSTALLPATH)=' $(DESTDIR)$(ICONPATH)/Vocaluxe.desktop

